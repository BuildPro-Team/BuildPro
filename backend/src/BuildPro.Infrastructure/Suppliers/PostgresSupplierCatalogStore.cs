using System.Data;
using BuildPro.Application.Suppliers;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.Infrastructure.Suppliers;

internal sealed partial class PostgresSupplierCatalogStore(IDbContextFactory<BuildProDbContext>? factory = null)
    : ISupplierCatalogStore
{
    private const string CatalogCollation = "pg_unicode_fast";
    private const int MaxWriteAttempts = 3;

    public Task<SupplierResult<bool>> CheckAccessAsync(SupplierActor actor, SupplierAudience audience, CancellationToken ct) =>
        ReadAsync(actor, audience, _ => Task.FromResult(SupplierResult<bool>.Success(true)), ct);

    public Task<SupplierResult<SupplierVersion<OwnSupplier>>> OwnProfileAsync(SupplierActor actor, CancellationToken ct) =>
        ReadAsync(actor, SupplierAudience.Owner, async db =>
        {
            var profile = await FindOwnProfileAsync(db, actor, ct);
            return profile is null ? Missing<SupplierVersion<OwnSupplier>>() : ProfileVersion(db, profile);
        }, ct);

    public Task<SupplierResult<SupplierVersion<OwnSupplier>>> WriteProfileAsync(
        SupplierActor actor, SupplierProfileWrite command, CancellationToken ct) =>
        WriteAsync(actor, async db =>
        {
            if (command.Operation == SupplierProfileOperation.Create)
                return await CreateProfileAsync(db, actor, command.CompanyName, ct);

            await db.Database.SqlQuery<Guid>($"""
                SELECT supplier_id AS "Value" FROM public.suppliers
                WHERE organization_id = {actor.OrganizationId!.Value} FOR UPDATE
                """).ToListAsync(ct);
            var profile = await FindOwnProfileAsync(db, actor, ct);
            if (profile is null) return Missing<SupplierVersion<OwnSupplier>>();

            var outcome = SupplierCatalogService.ApplyProfile(profile, command, ProfileVersion(db, profile).Value!.Revision);
            if (outcome.Error is not null) return new(null, outcome.Error);
            if (outcome.Value) await db.SaveChangesAsync(ct);
            return ProfileVersion(db, profile);
        }, ct);

    private static async Task<SupplierResult<SupplierVersion<OwnSupplier>>> CreateProfileAsync(
        BuildProDbContext db, SupplierActor actor, string? companyName, CancellationToken ct)
    {
        var outcome = SupplierCatalogService.CreateProfile(actor.OrganizationId!.Value, companyName);
        if (outcome.Error is not null) return new(null, outcome.Error);
        var supplier = outcome.Value!;

        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(ct);
        return ProfileVersion(db, supplier);
    }

    private static Task<Supplier?> FindOwnProfileAsync(BuildProDbContext db, SupplierActor actor, CancellationToken ct) =>
        db.Suppliers.SingleOrDefaultAsync(supplier => supplier.OrganizationId == actor.OrganizationId, ct);

    private static SupplierResult<SupplierVersion<OwnSupplier>> ProfileVersion(BuildProDbContext db, Supplier supplier)
    {
        var value = SupplierCatalogService.Profile(supplier);
        return SupplierResult<SupplierVersion<OwnSupplier>>.Success(
            new(value, SupplierRevision.ForProfile(value, db.Entry(supplier).Property<uint>("xmin").CurrentValue)));
    }

    private static SupplierResult<SupplierVersion<OwnListing>> ListingVersion(BuildProDbContext db, SupplierMaterial listing)
    {
        var value = SupplierCatalogService.Listing(listing);
        return SupplierResult<SupplierVersion<OwnListing>>.Success(
            new(value, SupplierRevision.ForListing(value, db.Entry(listing).Property<uint>("xmin").CurrentValue)));
    }

    private async Task<SupplierResult<T>> ReadAsync<T>(SupplierActor actor, SupplierAudience audience,
        Func<BuildProDbContext, Task<SupplierResult<T>>> read, CancellationToken ct)
    {
        if (factory is null) return SupplierResult<T>.Fail(SupplierFailure.Unavailable);
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            if (!await IsEligibleAsync(db, actor, audience, ct)) return SupplierResult<T>.Fail(SupplierFailure.Denied);
            var result = await read(db);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (Exception exception) when (!ct.IsCancellationRequested &&
            (IsUnavailable(exception) || IsRetryableAbort(exception)))
        {
            return SupplierResult<T>.Fail(SupplierFailure.Unavailable);
        }
    }

    private async Task<SupplierResult<T>> WriteAsync<T>(SupplierActor actor,
        Func<BuildProDbContext, Task<SupplierResult<T>>> write, CancellationToken ct)
    {
        if (factory is null) return SupplierResult<T>.Fail(SupplierFailure.Unavailable);
        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await using var db = await factory.CreateDbContextAsync(ct);
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                if (!await LockEligibleOwnerAsync(db, actor, ct)) return SupplierResult<T>.Fail(SupplierFailure.Denied);
                var result = await write(db);
                if (result.Error is null) await transaction.CommitAsync(ct);
                return result;
            }
            catch (Exception exception) when (!ct.IsCancellationRequested && IsRetryableAbort(exception))
            {
                // The transaction and context have been disposed. A network/ambiguous commit
                // failure never takes this path.
            }
            catch (DbUpdateException exception) when (Duplicate(exception) is not null)
            {
                return SupplierResult<T>.Fail(Duplicate(exception)!.Value);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested && IsUnavailable(exception))
            {
                return SupplierResult<T>.Fail(SupplierFailure.Unavailable);
            }
        }
        ct.ThrowIfCancellationRequested();
        return SupplierResult<T>.Fail(SupplierFailure.Unavailable);
    }

    private static async Task<bool> LockEligibleOwnerAsync(BuildProDbContext db, SupplierActor actor, CancellationToken ct)
    {
        if (actor.OrganizationId is not Guid organizationId || actor.UserId == Guid.Empty) return false;
        var organization = await db.Database.SqlQuery<Guid>($"""
            SELECT organization_id AS "Value" FROM public.organizations
            WHERE organization_id = {organizationId} FOR SHARE
            """).ToListAsync(ct);
        if (organization.Count == 0) return false;
        var user = await db.Database.SqlQuery<Guid>($"""
            SELECT user_id AS "Value" FROM public.users WHERE user_id = {actor.UserId} FOR SHARE
            """).ToListAsync(ct);
        return user.Count == 1 && await IsEligibleAsync(db, actor, SupplierAudience.Owner, ct);
    }

    private static Task<bool> IsEligibleAsync(BuildProDbContext db, SupplierActor actor, SupplierAudience audience,
        CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || actor.OrganizationId is not Guid organizationId)
            return Task.FromResult(false);

        var organizationType = audience == SupplierAudience.Owner
            ? OrganizationType.Supplier : OrganizationType.ConstructionCompany;
        var role = audience == SupplierAudience.Owner ? RoleCodes.Supplier : RoleCodes.ProcurementOfficer;
        return (from user in db.Users
                join organization in db.Organizations on user.OrganizationId equals (Guid?)organization.Id
                where user.Id == actor.UserId && organization.Id == organizationId
                    && user.Status == UserStatus.Active && organization.Status == OrganizationStatus.Active
                    && organization.Type == organizationType && user.Roles.Any(assignment => assignment.Role.Code == role)
                select user.Id).AnyAsync(ct);
    }

    private static SupplierResult<T> Missing<T>() => SupplierResult<T>.Fail(SupplierFailure.Missing);

    private static Exception Root(Exception exception) =>
        exception is DbUpdateException { InnerException: { } inner } ? inner : exception;

    private static bool IsRetryableAbort(Exception exception) =>
        Root(exception) is MaterialCategoryChangedException or PostgresException
        { SqlState: PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure };

    private static bool IsUnavailable(Exception exception) => Root(exception) switch
    {
        PostgresException postgres => postgres.SqlState.StartsWith("08", StringComparison.Ordinal)
            || postgres.SqlState.StartsWith("53", StringComparison.Ordinal)
            || postgres.SqlState.StartsWith("54", StringComparison.Ordinal)
            || postgres.SqlState is PostgresErrorCodes.AdminShutdown or PostgresErrorCodes.CrashShutdown
                or PostgresErrorCodes.CannotConnectNow,
        NpgsqlException or TimeoutException => true,
        _ => false
    };

    private static SupplierFailure? Duplicate(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
            ? postgres.ConstraintName switch
            {
                "ux_suppliers_organization_id" => SupplierFailure.ProfileExists,
                "ux_supplier_materials_supplier_material" => SupplierFailure.MaterialExists,
                "ux_supplier_materials_supplier_sku_normalized" => SupplierFailure.SkuExists,
                _ => null
            } : null;

    private sealed class MaterialCategoryChangedException : Exception;
}
