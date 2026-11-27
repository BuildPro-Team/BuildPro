using System.Data;
using System.Net;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Suppliers;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Materials;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.IntegrationTests.Suppliers;

public sealed partial class SupplierCatalogApiTests
{
    [PostgresTheory]
    [InlineData(IdentityChange.SupplierRoleRemoved, false, true)]
    [InlineData(IdentityChange.SupplierRoleRemoved, false, false)]
    [InlineData(IdentityChange.SupplierRoleRemoved, true, true)]
    [InlineData(IdentityChange.SupplierRoleRemoved, true, false)]
    [InlineData(IdentityChange.UserDeactivated, false, true)]
    [InlineData(IdentityChange.UserDeactivated, false, false)]
    [InlineData(IdentityChange.UserDeactivated, true, true)]
    [InlineData(IdentityChange.UserDeactivated, true, false)]
    [InlineData(IdentityChange.OrganizationDeactivated, false, true)]
    [InlineData(IdentityChange.OrganizationDeactivated, false, false)]
    [InlineData(IdentityChange.OrganizationDeactivated, true, true)]
    [InlineData(IdentityChange.OrganizationDeactivated, true, false)]
    public async Task Supplier_update_and_identity_change_serialize_in_both_commit_orders(IdentityChange change,
        bool updateListing, bool identityFirst)
    {
        var actor = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var (material, _) = await MaterialsAsync();
        var organizationChange = change == IdentityChange.OrganizationDeactivated;
        var lockTable = organizationChange ? "organizations" : "users";
        var gate = new WriteGate(updateListing ? "UPDATE supplier_materials " : "UPDATE suppliers ",
            identityFirst ? $"FROM public.{lockTable}" : $"FROM {lockTable}", identityFirst ? "FOR SHARE" : "FOR UPDATE",
            holdBeforeSecondLock: identityFirst);
        var observed = Observe(gate);
        using var factory = new MaterialCatalogApiFactory(_auth, contextFactory: observed);
        using var client = await ClientAsync(factory, actor);
        var (profile, listing) = await SeedCatalogAsync(client, material.Id);
        gate.ObserveSecondLock();
        var path = updateListing ? listing.Headers.Location!.OriginalString : Profile;
        const string updated = "Changed by Supplier";
        var originalTag = Tag(updateListing ? listing : profile);
        object patch = updateListing ? new { productDescription = updated } : new { companyName = updated };
        Task<HttpResponseMessage> WriteAsync(CancellationToken ct = default) =>
            SendAsync(client, HttpMethod.Patch, path, patch, originalTag, ct);
        var before = await SupplierStateAsync();
        var snapshot = await CatalogSnapshotAsync();
        var timeout = TimeSpan.FromSeconds(10);

        await using var identityDb = observed.CreateDbContext();
        using var race = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        Task<HttpResponseMessage>? pendingWrite = null;
        Task? pendingIdentityChange = null;
        HttpResponseMessage response;
        try
        {
            response = identityFirst ? await IdentityWinsAsync() : await SupplierWinsAsync();
        }
        finally
        {
            gate.Release();
            await race.CancelAsync();
            if (pendingWrite is not null) await ((Task)pendingWrite).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (pendingIdentityChange is not null) await pendingIdentityChange.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        using var result = response;

        if (identityFirst)
        {
            await ErrorAsync(result, HttpStatusCode.Forbidden, "ACCESS_DENIED");
            Assert.Equal(snapshot, await CatalogSnapshotAsync());
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            Assert.NotEqual(originalTag, Tag(result));
            Assert.Equal(updated, (await BodyAsync(result)).GetProperty(updateListing ? "productDescription" : "companyName").GetString());
            var after = await SupplierStateAsync();
            Assert.Equal(SupplierStatus.Active, after.Profile.Status);
            if (updateListing)
            {
                Assert.Equal(before.Profile, after.Profile);
                Assert.Equal(updated, after.Listing.Description);
                Assert.NotEqual(before.Listing.Revision, after.Listing.Revision);
            }
            else
            {
                Assert.Equal(before.Listing, after.Listing);
                Assert.Equal(updated, after.Profile.Name);
                Assert.NotEqual(before.Profile.Revision, after.Profile.Revision);
            }
        }

        await using var verification = Db();
        var session = await verification.AuthenticationSessions.SingleAsync(row => row.UserId == actor.Id);
        Assert.NotNull(session.RevokedAt);
        var committed = await CatalogSnapshotAsync();
        await ErrorAsync(await WriteAsync(), HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
        Assert.Equal(committed, await CatalogSnapshotAsync());

        async Task<HttpResponseMessage> IdentityWinsAsync()
        {
            await using var transaction = await identityDb.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, race.Token);
            await ApplyIdentityChangeAsync(identityDb, actor, change, race.Token);
            var identityPid = ((NpgsqlConnection)identityDb.Database.GetDbConnection()).ProcessID;
            pendingWrite = WriteAsync(race.Token);
            var supplierPid = await gate.SecondLockAttempted.WaitAsync(timeout);
            Assert.NotEqual(identityPid, supplierPid);
            Assert.False(pendingWrite.IsCompleted);
            Assert.Equal(before, await SupplierStateAsync());
            await transaction.CommitAsync(race.Token);
            gate.Release();
            return await pendingWrite.WaitAsync(timeout);
        }

        async Task<HttpResponseMessage> SupplierWinsAsync()
        {
            pendingWrite = WriteAsync(race.Token);
            var supplierPid = await gate.FirstStatementFinished.WaitAsync(timeout);
            pendingIdentityChange = ApplyIdentityChangeAsync(identityDb, actor, change, race.Token);
            var identityPid = await gate.SecondLockAttempted.WaitAsync(timeout);
            await AssertPostgresBlockedByAsync(identityPid, supplierPid, pendingIdentityChange);
            Assert.Equal(before, await SupplierStateAsync());
            gate.Release();
            var write = await pendingWrite.WaitAsync(timeout);
            await pendingIdentityChange.WaitAsync(timeout);
            return write;
        }
    }

    private async Task AssertPostgresBlockedByAsync(int waitingPid, int blockingPid, Task waitingOperation)
    {
        Assert.NotEqual(waitingPid, blockingPid);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var poll = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
        await using var monitor = Db();
        await monitor.Database.OpenConnectionAsync(deadline.Token);
        try
        {
            do
            {
                if (await monitor.Database.SqlQuery<bool>($"""
                    SELECT {blockingPid} = ANY(pg_blocking_pids({waitingPid})) AS "Value"
                    """).SingleAsync(deadline.Token)) return;
                Assert.False(waitingOperation.IsCompleted, "The second operation finished without waiting for the first transaction.");
            }
            while (await poll.WaitForNextTickAsync(deadline.Token));
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            var activity = await monitor.Database.SqlQuery<string>($"""
                SELECT concat(pid, ': ', state, '/', wait_event_type, '/', wait_event, ' blockers=', pg_blocking_pids(pid)) AS "Value"
                FROM pg_stat_activity WHERE pid IN ({waitingPid}, {blockingPid})
                """).ToListAsync();
            Assert.Fail($"PostgreSQL did not report {waitingPid} waiting on {blockingPid}: {string.Join("; ", activity)}");
        }
    }

    private async Task<((string Name, SupplierStatus Status, uint Revision) Profile, (string? Description, uint Revision) Listing)>
        SupplierStateAsync()
    {
        await using var db = Db();
        var profile = await db.Suppliers.Select(row => new { row.CompanyName, row.Status, Revision = EF.Property<uint>(row, "xmin") }).SingleAsync();
        var listing = await db.SupplierMaterials.Select(row => new { row.ProductDescription, Revision = EF.Property<uint>(row, "xmin") }).SingleAsync();
        return ((profile.CompanyName, profile.Status, profile.Revision), (listing.ProductDescription, listing.Revision));
    }
}
