using System.Net;
using System.Net.Http.Json;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Materials;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.IntegrationTests.Suppliers;

public sealed partial class SupplierCatalogApiTests
{
    [PostgresTheory]
    [InlineData(OrganizationType.Supplier, RoleCodes.Supplier, null, true, false, true, false)]
    [InlineData(OrganizationType.Supplier, RoleCodes.ProcurementOfficer, null, false, false, true, true)]
    [InlineData(OrganizationType.Supplier, RoleCodes.Supplier, RoleCodes.ProcurementOfficer, true, false, true, true)]
    [InlineData(OrganizationType.ConstructionCompany, RoleCodes.Supplier, null, false, false, true, false)]
    [InlineData(OrganizationType.ConstructionCompany, RoleCodes.ProcurementOfficer, null, false, true, true, true)]
    [InlineData(OrganizationType.ConstructionCompany, RoleCodes.Supplier, RoleCodes.ProcurementOfficer, false, true, true, true)]
    [InlineData(OrganizationType.Supplier, RoleCodes.Manager, null, false, false, true, false)]
    [InlineData(OrganizationType.ConstructionCompany, RoleCodes.Manager, null, false, false, true, false)]
    [InlineData(OrganizationType.Supplier, RoleCodes.SiteEngineer, null, false, false, true, false)]
    [InlineData(OrganizationType.ConstructionCompany, RoleCodes.SiteEngineer, null, false, false, true, false)]
    [InlineData(OrganizationType.Supplier, RoleCodes.SystemAdministrator, null, false, false, false, false)]
    [InlineData(OrganizationType.ConstructionCompany, RoleCodes.SystemAdministrator, null, false, false, false, false)]
    [InlineData(null, RoleCodes.SystemAdministrator, null, false, false, false, false)]
    public async Task Supplier_scope_and_SEC08_follow_the_role_and_organization_matrix(OrganizationType? organizationType,
        string role, string? secondRole, bool ownerAllowed, bool buyerAllowed, bool globalRead, bool globalWrite)
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var actor = await UserAsync(organizationType, role, additionalRole: secondRole);
        var (listed, unlisted) = await MaterialsAsync();
        using var factory = new MaterialCatalogApiFactory(_auth);
        using var seller = await ClientAsync(factory, owner);
        using var client = await ClientAsync(factory, actor);
        var (profile, listing) = await SeedCatalogAsync(seller, listed.Id);
        var supplierId = (await BodyAsync(profile)).GetProperty("supplierId").GetGuid();

        if (ownerAllowed)
            await AssertOwnerOperationsAllowedAsync(client, listed.Id);
        else
        {
            var before = await CatalogSnapshotAsync();
            await AssertOwnerOperationsDeniedAsync(client, profile, listing, unlisted.Id, HttpStatusCode.Forbidden, "ACCESS_DENIED");
            Assert.Equal(before, await CatalogSnapshotAsync());
        }

        var beforeDiscovery = await CatalogSnapshotAsync();
        await AssertBuyerOperationsAsync(client, supplierId, listed.Id,
            buyerAllowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden, "ACCESS_DENIED");
        Assert.Equal(beforeDiscovery, await CatalogSnapshotAsync());

        await AssertGlobalCatalogAsync(factory, client, globalRead, globalWrite);
    }

    [PostgresTheory]
    [InlineData(IdentityChange.SupplierRoleRemoved, true)]
    [InlineData(IdentityChange.ProcurementRoleRemoved, false)]
    [InlineData(IdentityChange.UserDeactivated, true)]
    [InlineData(IdentityChange.UserDeactivated, false)]
    [InlineData(IdentityChange.OrganizationDeactivated, true)]
    [InlineData(IdentityChange.OrganizationDeactivated, false)]
    [InlineData(IdentityChange.SessionLoggedOut, true)]
    [InlineData(IdentityChange.SessionLoggedOut, false)]
    public async Task Committed_identity_invalidation_challenges_every_catalog_route(IdentityChange change, bool ownerContext)
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var actor = await UserAsync(ownerContext ? OrganizationType.Supplier : OrganizationType.ConstructionCompany,
            RoleCodes.Supplier, ownerContext ? owner.OrganizationId : null, RoleCodes.ProcurementOfficer);
        var (listed, unlisted) = await MaterialsAsync();
        using var factory = new MaterialCatalogApiFactory(_auth);
        using var seller = await ClientAsync(factory, owner);
        using var client = await ClientAsync(factory, actor);
        var (profile, listing) = await SeedCatalogAsync(seller, listed.Id);
        var supplierId = (await BodyAsync(profile)).GetProperty("supplierId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(ownerContext ? Profile : Directory)).StatusCode);

        if (change == IdentityChange.SessionLoggedOut)
        {
            using var logout = await client.PostAsync("/api/v1/auth/logout", null);
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        }
        else
        {
            await using var db = fixture.CreateContext();
            await ApplyIdentityChangeAsync(db, actor, change);
        }

        var before = await CatalogSnapshotAsync();
        await AssertOwnerOperationsDeniedAsync(client, profile, listing, unlisted.Id, HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
        await AssertBuyerOperationsAsync(client, supplierId, listed.Id, HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/materials")).StatusCode);
        Assert.Equal(before, await CatalogSnapshotAsync());
        await using (var db = Db())
            Assert.NotNull((await db.AuthenticationSessions.SingleAsync(row => row.UserId == actor.Id)).RevokedAt);

        if (change is IdentityChange.SupplierRoleRemoved or IdentityChange.ProcurementRoleRemoved)
        {
            using var fresh = await ClientAsync(factory, actor);
            Assert.Equal(HttpStatusCode.OK, (await fresh.GetAsync("/api/v1/me")).StatusCode);
            if (ownerContext)
                await AssertOwnerOperationsDeniedAsync(fresh, profile, listing, unlisted.Id, HttpStatusCode.Forbidden, "ACCESS_DENIED");
            else
                await AssertBuyerOperationsAsync(fresh, supplierId, listed.Id, HttpStatusCode.Forbidden, "ACCESS_DENIED");
            Assert.Equal(HttpStatusCode.OK, (await fresh.GetAsync("/api/v1/materials")).StatusCode);
            Assert.Equal(before, await CatalogSnapshotAsync());
        }
        else if (change is IdentityChange.UserDeactivated or IdentityChange.OrganizationDeactivated)
        {
            using var fresh = factory.Client();
            using var login = await fresh.PostAsJsonAsync("/api/v1/auth/mobile/login",
                new { email = actor.Email, password = AuthenticationHarness.Password });
            Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        }
    }

    [PostgresFact]
    public async Task A_supplier_cannot_read_or_update_another_suppliers_listing_even_with_its_current_revision()
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var outsider = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var (material, _) = await MaterialsAsync();
        using var factory = new MaterialCatalogApiFactory(_auth);
        using var seller = await ClientAsync(factory, owner);
        using var other = await ClientAsync(factory, outsider);
        var (_, foreignListing) = await SeedCatalogAsync(seller, material.Id);
        var (_, ownListing) = await SeedCatalogAsync(other, material.Id);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync(ownListing.Headers.Location)).StatusCode);
        var before = await CatalogSnapshotAsync();

        foreach (var target in new[] { foreignListing.Headers.Location!.OriginalString, $"{Listings}/{Guid.NewGuid():D}" })
        {
            await ErrorAsync(await other.GetAsync(target), HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND");
            await ErrorAsync(await SendAsync(other, HttpMethod.Patch, target, new { productDescription = "Denied" }, Tag(foreignListing)),
                HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND");
        }

        Assert.Equal(before, await CatalogSnapshotAsync());
    }

    private static async Task<(HttpResponseMessage Profile, HttpResponseMessage Listing)> SeedCatalogAsync(HttpClient client,
        Guid materialId)
    {
        var profile = await CreateProfileAsync(client);
        var listing = await client.PostAsJsonAsync(Listings, new { materialId, productDescription = "Original" });
        Assert.Equal(HttpStatusCode.Created, listing.StatusCode);
        return (profile, listing);
    }

    private static async Task AssertOwnerOperationsAllowedAsync(HttpClient client, Guid materialId)
    {
        var (profile, listing) = await SeedCatalogAsync(client, materialId);
        var listingPath = listing.Headers.Location!.OriginalString;
        using var read = await client.GetAsync(Profile);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(Tag(profile), Tag(read));
        using var page = await client.GetAsync(Listings);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Single((await BodyAsync(page)).GetProperty("data").EnumerateArray());
        using var detail = await client.GetAsync(listingPath);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Equal(Tag(listing), Tag(detail));
        using var listingPatch = await SendAsync(client, HttpMethod.Patch, listingPath,
            new { productDescription = "Updated" }, Tag(listing));
        Assert.Equal(HttpStatusCode.OK, listingPatch.StatusCode);
        Assert.NotEqual(Tag(listing), Tag(listingPatch));
        using var profilePatch = await SendAsync(client, HttpMethod.Patch, Profile, new { companyName = "Updated" }, Tag(profile));
        Assert.Equal(HttpStatusCode.OK, profilePatch.StatusCode);
        Assert.NotEqual(Tag(profile), Tag(profilePatch));
        using var inactive = await client.PostAsJsonAsync(Profile + "/deactivate", new { expectedSupplierRevision = Token(profilePatch) });
        Assert.Equal(HttpStatusCode.OK, inactive.StatusCode);
        Assert.Equal("INACTIVE", (await BodyAsync(inactive)).GetProperty("status").GetString());
        using var active = await client.PostAsJsonAsync(Profile + "/activate", new { expectedSupplierRevision = Token(inactive) });
        Assert.Equal(HttpStatusCode.OK, active.StatusCode);
        Assert.Equal("ACTIVE", (await BodyAsync(active)).GetProperty("status").GetString());
    }

    private static async Task AssertOwnerOperationsDeniedAsync(HttpClient client, HttpResponseMessage profile,
        HttpResponseMessage listing, Guid unlistedId, HttpStatusCode status, string code)
    {
        var listingPath = listing.Headers.Location!.OriginalString;
        foreach (var path in new[] { Profile, Listings, listingPath })
            await ErrorAsync(await client.GetAsync(path), status, code);
        await ErrorAsync(await client.PostAsJsonAsync(Profile, new { companyName = "Denied" }), status, code);
        await ErrorAsync(await SendAsync(client, HttpMethod.Patch, Profile, new { companyName = "Denied" }, Tag(profile)), status, code);
        foreach (var action in new[] { "activate", "deactivate" })
            await ErrorAsync(await client.PostAsJsonAsync(Profile + "/" + action, new { expectedSupplierRevision = Token(profile) }), status, code);
        await ErrorAsync(await client.PostAsJsonAsync(Listings, new { materialId = unlistedId }), status, code);
        await ErrorAsync(await SendAsync(client, HttpMethod.Patch, listingPath, new { productDescription = "Denied" }, Tag(listing)), status, code);
    }

    private static async Task AssertBuyerOperationsAsync(HttpClient client, Guid supplierId, Guid materialId,
        HttpStatusCode status, string code)
    {
        var detail = $"{Directory}/{supplierId:D}";
        foreach (var path in new[] { Directory, detail, detail + "/materials" })
        {
            using var response = await client.GetAsync(path);
            if (status != HttpStatusCode.OK)
            {
                await ErrorAsync(response, status, code);
                continue;
            }

            Assert.Equal(status, response.StatusCode);
            var body = await BodyAsync(response);
            if (path == Directory)
                Assert.Contains(body.GetProperty("data").EnumerateArray(), item => item.GetProperty("supplierId").GetGuid() == supplierId);
            else if (path == detail)
                Assert.Equal(supplierId, body.GetProperty("supplierId").GetGuid());
            else
                Assert.Equal(materialId, Assert.Single(body.GetProperty("data").EnumerateArray()).GetProperty("materialId").GetGuid());
        }
    }

    private async Task AssertGlobalCatalogAsync(MaterialCatalogApiFactory factory, HttpClient client, bool canRead, bool canWrite)
    {
        var category = MaterialCategory.Create("Unreferenced shared category");
        var material = Material.Create(category.Id, "Unreferenced shared material", "unit", null);
        await using (var db = Db())
        {
            db.AddRange(category, material);
            await db.SaveChangesAsync();
        }

        const string categories = "/api/v1/material-categories";
        const string materials = "/api/v1/materials";
        var categoryPath = $"{categories}/{category.Id:D}";
        var materialPath = $"{materials}/{material.Id:D}";
        var reader = await UserAsync(OrganizationType.ConstructionCompany, RoleCodes.ProcurementOfficer);
        using var authorized = await ClientAsync(factory, reader);
        using var categoryDetail = await authorized.GetAsync(categoryPath);
        using var materialDetail = await authorized.GetAsync(materialPath);
        Assert.Equal(HttpStatusCode.OK, categoryDetail.StatusCode);
        Assert.Equal(HttpStatusCode.OK, materialDetail.StatusCode);
        var before = await CatalogSnapshotAsync();

        foreach (var path in new[] { categories, materials, categoryPath, materialPath })
        {
            using var read = await client.GetAsync(path);
            Assert.Equal(canRead ? HttpStatusCode.OK : HttpStatusCode.Forbidden, read.StatusCode);
        }
        using var createCategory = await client.PostAsJsonAsync(categories, new { name = "New shared category" });
        using var createMaterial = await client.PostAsJsonAsync(materials,
            new { materialCategoryId = category.Id, name = "New shared material", defaultUnit = "unit" });
        using var patchMaterial = await SendAsync(client, HttpMethod.Patch, materialPath, new { name = "Renamed shared material" }, Tag(materialDetail));
        using var patchCategory = await SendAsync(client, HttpMethod.Patch, categoryPath, new { name = "Renamed shared category" }, Tag(categoryDetail));
        Assert.Equal(canWrite ? HttpStatusCode.Created : HttpStatusCode.Forbidden, createCategory.StatusCode);
        Assert.Equal(canWrite ? HttpStatusCode.Created : HttpStatusCode.Forbidden, createMaterial.StatusCode);
        Assert.Equal(canWrite ? HttpStatusCode.OK : HttpStatusCode.Forbidden, patchCategory.StatusCode);
        Assert.Equal(canWrite ? HttpStatusCode.OK : HttpStatusCode.Forbidden, patchMaterial.StatusCode);
        if (!canWrite) Assert.Equal(before, await CatalogSnapshotAsync());
    }

    private async Task<string> CatalogSnapshotAsync()
    {
        await using var db = Db();
        return await db.Database.SqlQueryRaw<string>("""
            SELECT jsonb_build_array(
                (SELECT jsonb_agg(to_jsonb(s) || jsonb_build_object('revision', s.xmin::text) ORDER BY supplier_id) FROM suppliers s),
                (SELECT jsonb_agg(to_jsonb(l) || jsonb_build_object('revision', l.xmin::text) ORDER BY supplier_material_id) FROM supplier_materials l),
                (SELECT jsonb_agg(to_jsonb(m) || jsonb_build_object('revision', m.xmin::text) ORDER BY material_id) FROM materials m),
                (SELECT jsonb_agg(to_jsonb(c) || jsonb_build_object('revision', c.xmin::text) ORDER BY material_category_id) FROM material_categories c)
            )::text AS "Value"
            """).SingleAsync();
    }

    private static async Task ApplyIdentityChangeAsync(BuildProDbContext db, User actor, IdentityChange change,
        CancellationToken ct = default)
    {
        if (change == IdentityChange.OrganizationDeactivated)
        {
            var organization = await db.Organizations.SingleAsync(row => row.Id == actor.OrganizationId, ct);
            organization.ChangeStatus(OrganizationStatus.Inactive);
        }
        else
        {
            var user = await db.Users.Include(row => row.Roles).ThenInclude(row => row.Role).SingleAsync(row => row.Id == actor.Id, ct);
            switch (change)
            {
                case IdentityChange.UserDeactivated:
                    user.ChangeStatus(UserStatus.Inactive);
                    break;
                case IdentityChange.SupplierRoleRemoved:
                    user.RemoveRole(user.Roles.Single(assignment => assignment.Role.Code == RoleCodes.Supplier).RoleId);
                    break;
                case IdentityChange.ProcurementRoleRemoved:
                    user.RemoveRole(user.Roles.Single(assignment => assignment.Role.Code == RoleCodes.ProcurementOfficer).RoleId);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(change));
            }
        }
        await db.SaveChangesAsync(ct);
    }

    public enum IdentityChange { SupplierRoleRemoved, ProcurementRoleRemoved, UserDeactivated, OrganizationDeactivated, SessionLoggedOut }
}
