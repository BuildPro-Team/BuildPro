using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BuildPro.Application.Materials;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Materials;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace BuildPro.IntegrationTests.Suppliers;

[Collection("PostgreSQL")]
public sealed partial class SupplierCatalogApiTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Profile = "/api/v1/suppliers/me";
    private const string Listings = Profile + "/materials";
    private const string Directory = "/api/v1/suppliers";
    private static readonly PasswordHash Hash = new PasswordHashingService().Hash(AuthenticationHarness.Password);
    private readonly AuthenticationHarness _auth = new(fixture);

    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Two_owners_in_the_same_organization_bootstrap_once_and_share_conditional_lifecycle()
    {
        var first = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var second = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier, first.OrganizationId);
        using var factory = new MaterialCatalogApiFactory(_auth);
        using var one = await ClientAsync(factory, first);
        using var two = await ClientAsync(factory, second);

        var responses = await Task.WhenAll(one.PostAsJsonAsync(Profile, new { companyName = "First" }),
            two.PostAsJsonAsync(Profile, new { companyName = "Second" }));
        var created = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        await ErrorAsync(Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict, "SUPPLIER_PROFILE_EXISTS");
        Assert.Equal(Profile, created.Headers.Location?.OriginalString);

        var initial = await two.GetAsync(Profile);
        Assert.Equal(created.Headers.ETag, initial.Headers.ETag);
        var profileId = (await BodyAsync(initial)).GetProperty("supplierId").GetGuid();
        var noOp = await SendAsync(two, HttpMethod.Patch, Profile,
            new { companyName = "  " + (await BodyAsync(created)).GetProperty("companyName").GetString() + "  " }, Tag(initial));
        Assert.Equal(HttpStatusCode.OK, noOp.StatusCode);
        Assert.Equal(initial.Headers.ETag, noOp.Headers.ETag);

        var inactive = await one.PostAsJsonAsync(Profile + "/deactivate", new { expectedSupplierRevision = Token(initial) });
        Assert.Equal(HttpStatusCode.OK, inactive.StatusCode);
        Assert.Equal(Profile, inactive.Content.Headers.ContentLocation?.OriginalString);
        Assert.Equal("INACTIVE", (await BodyAsync(inactive)).GetProperty("status").GetString());
        await ErrorAsync(await two.PostAsJsonAsync(Profile + "/deactivate", new { expectedSupplierRevision = Token(initial) }),
            HttpStatusCode.Conflict, "SUPPLIER_VERSION_CONFLICT");
        var activated = await two.PostAsJsonAsync(Profile + "/activate", new { expectedSupplierRevision = Token(inactive) });
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
        Assert.Equal(profileId, (await BodyAsync(activated)).GetProperty("supplierId").GetGuid());
        Assert.Equal("ACTIVE", (await BodyAsync(activated)).GetProperty("status").GetString());
        Assert.NotEqual(initial.Headers.ETag, activated.Headers.ETag);
    }

    [PostgresFact]
    public async Task Listing_uniqueness_nullable_fields_and_cross_resource_revisions_follow_contract()
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var (a, b) = await MaterialsAsync();
        using var factory = new MaterialCatalogApiFactory(_auth);
        using var client = await ClientAsync(factory, owner);
        var profile = await CreateProfileAsync(client);

        var attempts = await Task.WhenAll(
            client.PostAsJsonAsync(Listings, new { materialId = a.Id, supplierProductCode = "É-1", availabilityStatus = "UNAVAILABLE" }),
            client.PostAsJsonAsync(Listings, new { materialId = a.Id, supplierProductCode = "é-1", availabilityStatus = "UNAVAILABLE" }));
        var created = Assert.Single(attempts, response => response.StatusCode == HttpStatusCode.Created);
        await ErrorAsync(Assert.Single(attempts, response => response.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict, "SUPPLIER_MATERIAL_EXISTS");
        var path = created.Headers.Location!.OriginalString;
        await ErrorAsync(await client.PostAsJsonAsync(Listings, new { materialId = b.Id, supplierProductCode = "é-1" }),
            HttpStatusCode.Conflict, "SUPPLIER_SKU_EXISTS");

        var noOp = await SendAsync(client, HttpMethod.Patch, path, new { availabilityStatus = "UNAVAILABLE" }, Tag(created));
        Assert.Equal(created.Headers.ETag, noOp.Headers.ETag);
        await ErrorAsync(await SendAsync(client, HttpMethod.Patch, path, new { productDescription = "Wrong target" }, Tag(profile)),
            HttpStatusCode.PreconditionFailed, "SUPPLIER_VERSION_CONFLICT");

        var changed = await SendAsync(client, HttpMethod.Patch, path,
            new { availabilityStatus = (string?)null, productDescription = "  stored description  " }, Tag(created));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var listing = await BodyAsync(changed);
        Assert.Equal(JsonValueKind.Null, listing.GetProperty("availabilityStatus").ValueKind);
        Assert.Equal("stored description", listing.GetProperty("productDescription").GetString());
        Assert.NotNull(listing.GetProperty("supplierProductCode").GetString());

        await ErrorAsync(await SendAsync(client, HttpMethod.Patch, path, new { productDescription = "Stale" }, Tag(created)),
            HttpStatusCode.PreconditionFailed, "SUPPLIER_VERSION_CONFLICT");

        var inactive = await client.PostAsJsonAsync(Profile + "/deactivate", new { expectedSupplierRevision = Token(profile) });
        Assert.Equal(HttpStatusCode.OK, inactive.StatusCode);
        await ErrorAsync(await SendAsync(client, HttpMethod.Patch, path, new { productDescription = "Blocked" }),
            HttpStatusCode.Conflict, "SUPPLIER_INACTIVE");
        Assert.Equal(changed.Headers.ETag, (await client.GetAsync(path)).Headers.ETag);
        var retained = await BodyAsync(await client.GetAsync(Listings + "?availabilityStatus=UNSPECIFIED"));
        Assert.Single(retained.GetProperty("data").EnumerateArray());
        Assert.Equal(0, (await BodyAsync(await client.GetAsync(Listings + "?availabilityStatus=UNAVAILABLE")))
            .GetProperty("page").GetProperty("totalItems").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(Profile + "/activate",
            new { expectedSupplierRevision = Token(inactive) })).StatusCode);
        Assert.Equal(changed.Headers.ETag, (await client.GetAsync(path)).Headers.ETag);
    }

    [PostgresFact]
    public async Task Discovery_applies_access_visibility_literal_search_and_filters_without_owner_fields()
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var other = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var buyer = await UserAsync(OrganizationType.ConstructionCompany, RoleCodes.ProcurementOfficer);
        var manager = await UserAsync(OrganizationType.ConstructionCompany, RoleCodes.Manager);
        var supplierProcurement = await UserAsync(OrganizationType.Supplier, RoleCodes.ProcurementOfficer);
        var wrongSupplierContext = await UserAsync(OrganizationType.ConstructionCompany, RoleCodes.Supplier);
        var (a, b) = await MaterialsAsync();
        using var factory = new MaterialCatalogApiFactory(_auth);
        using var seller = await ClientAsync(factory, owner);
        using var otherSeller = await ClientAsync(factory, other);
        using var procurement = await ClientAsync(factory, buyer);
        using var managerClient = await ClientAsync(factory, manager);
        using var supplierProcurementClient = await ClientAsync(factory, supplierProcurement);
        using var wrongSupplierClient = await ClientAsync(factory, wrongSupplierContext);
        var profile = await CreateProfileAsync(seller, "Élite 100%");
        var otherProfile = await CreateProfileAsync(otherSeller, "Other");
        var supplierId = (await BodyAsync(profile)).GetProperty("supplierId").GetGuid();
        var target = Directory + "/" + supplierId;

        var first = await seller.PostAsJsonAsync(Listings, new
        {
            materialId = a.Id, supplierProductCode = "Private SKU", productDescription = "Private description"
        });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await seller.PostAsJsonAsync(Listings,
            new { materialId = b.Id, availabilityStatus = "AVAILABLE" })).StatusCode);

        var full = await BodyAsync(await procurement.GetAsync(Directory + "?pageSize=1"));
        Assert.Equal(2, full.GetProperty("page").GetProperty("totalItems").GetInt64());
        Assert.Single(full.GetProperty("data").EnumerateArray());
        Assert.Single((await BodyAsync(await procurement.GetAsync(Directory + "?search=%C3%A9LITE%20100%25")))
            .GetProperty("data").EnumerateArray());
        Assert.Empty((await BodyAsync(await procurement.GetAsync(Directory + "?search=%25_other")))
            .GetProperty("data").EnumerateArray());
        Assert.Empty((await BodyAsync(await procurement.GetAsync(
            Directory + $"?materialId={a.Id:D}&availabilityStatus=AVAILABLE"))).GetProperty("data").EnumerateArray());

        foreach (var invalid in new[] { "?search=%FF", "?search=%00", "?page=0", "?pageSize=101",
            "?page=1&page=2", "?availabilityStatus=null" })
            await ErrorAsync(await procurement.GetAsync(Directory + invalid), HttpStatusCode.BadRequest, "SUPPLIER_INVALID_REQUEST");

        var view = await procurement.GetAsync(target);
        Assert.Null(view.Headers.ETag);
        Assert.Equal(new[] { "companyName", "supplierId" }, Keys(await BodyAsync(view)));
        var publicPage = await BodyAsync(await procurement.GetAsync(target + "/materials?availabilityStatus=UNSPECIFIED"));
        var publicListing = Assert.Single(publicPage.GetProperty("data").EnumerateArray());
        Assert.Equal(new[] { "availabilityStatus", "defaultUnit", "materialCategoryId", "materialCategoryName", "materialId", "name" },
            Keys(publicListing));
        Assert.Empty((await BodyAsync(await procurement.GetAsync(target + "/materials?search=Private")))
            .GetProperty("data").EnumerateArray());
        Assert.Single((await BodyAsync(await seller.GetAsync(Listings + "?search=PRIVATE")))
            .GetProperty("data").EnumerateArray());

        foreach (var url in new[] { Directory, target, target + "/materials" })
            await ErrorAsync(await managerClient.GetAsync(url), HttpStatusCode.Forbidden, "ACCESS_DENIED");
        await ErrorAsync(await supplierProcurementClient.GetAsync(Directory), HttpStatusCode.Forbidden, "ACCESS_DENIED");
        await ErrorAsync(await wrongSupplierClient.GetAsync(Profile), HttpStatusCode.Forbidden, "ACCESS_DENIED");
        await ErrorAsync(await procurement.GetAsync(Profile), HttpStatusCode.Forbidden, "ACCESS_DENIED");
        await ErrorAsync(await otherSeller.GetAsync(first.Headers.Location), HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND");
        await ErrorAsync(await SendAsync(otherSeller, HttpMethod.Patch, first.Headers.Location!.OriginalString, new { productDescription = "Blocked" }),
            HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND");

        Assert.Equal(HttpStatusCode.OK, (await seller.PostAsJsonAsync(Profile + "/deactivate",
            new { expectedSupplierRevision = Token(profile) })).StatusCode);

        await using var db = fixture.CreateContext();
        var targetOrganization = await db.Organizations.SingleAsync(row => row.Id == other.OrganizationId);
        targetOrganization.ChangeStatus(OrganizationStatus.Inactive);
        await db.SaveChangesAsync();
        var otherSupplierId = (await BodyAsync(otherProfile)).GetProperty("supplierId").GetGuid();
        foreach (var concealed in new[] { target, $"{Directory}/{otherSupplierId:D}", $"{Directory}/{Guid.NewGuid():D}" })
        {
            await ErrorAsync(await procurement.GetAsync(concealed), HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND");
            await ErrorAsync(await procurement.GetAsync(concealed + "/materials"), HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND");
        }
        Assert.Empty((await BodyAsync(await procurement.GetAsync(Directory))).GetProperty("data").EnumerateArray());
        await ErrorAsync(await otherSeller.GetAsync(Profile), HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
    }

    [PostgresFact]
    public async Task Auth_transport_and_request_validation_preserve_error_precedence()
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var buyer = await UserAsync(OrganizationType.ConstructionCompany, RoleCodes.ProcurementOfficer);
        using var factory = new MaterialCatalogApiFactory(_auth);
        using var client = await ClientAsync(factory, owner);
        using var buyerClient = await ClientAsync(factory, buyer);
        using var anonymous = factory.Client();
        await ErrorAsync(await anonymous.PostAsync(Profile, new StringContent("invalid")),
            HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
        await ErrorAsync(await buyerClient.PostAsync(Profile, new StringContent("invalid")),
            HttpStatusCode.Forbidden, "ACCESS_DENIED");
        await ErrorAsync(await client.PostAsync(Profile, new StringContent(new string('x', 16385))),
            HttpStatusCode.RequestEntityTooLarge, "SUPPLIER_PAYLOAD_TOO_LARGE");
        await ErrorAsync(await client.PostAsync(Profile, new StringContent("{}")),
            HttpStatusCode.UnsupportedMediaType, "SUPPLIER_UNSUPPORTED_MEDIA_TYPE");
        await ErrorAsync(await client.PostAsync(Profile, new StringContent(
            """{"companyName":"X","companyName":"Y"}""", Encoding.UTF8, "application/json")),
            HttpStatusCode.BadRequest, "SUPPLIER_INVALID_REQUEST");
        await ErrorAsync(await client.PostAsJsonAsync(Profile, new { companyName = "X", organizationId = Guid.NewGuid() }),
            HttpStatusCode.BadRequest, "SUPPLIER_INVALID_REQUEST");
        await ErrorAsync(await SendAsync(client, HttpMethod.Patch, Profile, new { companyName = "X" }),
            HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND");
        await ErrorAsync(await client.PostAsJsonAsync(Profile + "/activate", new { expectedSupplierRevision = 17 }),
            HttpStatusCode.NotFound, "RESOURCE_NOT_FOUND");
        var profile = await CreateProfileAsync(client);
        await ErrorAsync(await SendAsync(client, HttpMethod.Patch, Profile, new { companyName = "X" }),
            HttpStatusCode.PreconditionRequired, "SUPPLIER_PRECONDITION_REQUIRED");
        await ErrorAsync(await SendAsync(client, HttpMethod.Patch, Profile, new { companyName = "X" }, "*"),
            HttpStatusCode.BadRequest, "SUPPLIER_INVALID_REQUEST");
        await ErrorAsync(await client.PostAsJsonAsync(Profile + "/activate", new { expectedSupplierRevision = 17 }),
            HttpStatusCode.UnprocessableEntity, "SUPPLIER_VALIDATION_FAILED");
        await ErrorAsync(await SendAsync(client, HttpMethod.Post, Profile + "/activate",
            new { expectedSupplierRevision = Token(profile) }, Tag(profile)),
            HttpStatusCode.BadRequest, "SUPPLIER_INVALID_REQUEST");

        using var web = factory.Client();
        await SetCsrfAsync(web);
        var login = await web.PostAsJsonAsync("/api/v1/auth/login", new { email = owner.Email, password = AuthenticationHarness.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        web.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        await ErrorAsync(await SendAsync(web, HttpMethod.Patch, Profile, new { companyName = "Renamed" }, Tag(profile)),
            HttpStatusCode.BadRequest, "AUTH_CSRF_INVALID");
        await SetCsrfAsync(web);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(web, HttpMethod.Patch, Profile, new { companyName = "Renamed" },
            Tag(profile))).StatusCode);

        await using var db = fixture.CreateContext();
        var current = await db.Users.Include(row => row.Roles).SingleAsync(row => row.Id == owner.Id);
        current.RemoveRole(Assert.Single(current.Roles).RoleId);
        await db.SaveChangesAsync();
        await ErrorAsync(await client.GetAsync(Profile), HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
    }

    [PostgresTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task First_listing_and_material_category_updates_observe_both_commit_orders(bool listingFirst, bool renameCategory)
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var buyer = await UserAsync(OrganizationType.ConstructionCompany, RoleCodes.ProcurementOfficer);
        var (material, _) = await MaterialsAsync();
        var target = renameCategory ? $"/api/v1/material-categories/{material.MaterialCategoryId:D}" : $"/api/v1/materials/{material.Id:D}";
        var gate = new WriteGate(
            listingFirst ? "INSERT INTO supplier_materials" : renameCategory ? "UPDATE material_categories " : "UPDATE materials ",
            listingFirst ? "FROM material_categories" : "FROM public.material_categories",
            listingFirst ? "FOR UPDATE" : "FOR KEY SHARE");
        using var factory = new MaterialCatalogApiFactory(_auth, contextFactory: new ObservedContextFactory(fixture, gate));
        using var seller = await ClientAsync(factory, owner);
        using var writer = await ClientAsync(factory, buyer);
        await CreateProfileAsync(seller);
        var before = await writer.GetAsync(target);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Task<HttpResponseMessage> ListAsync() => seller.PostAsJsonAsync(Listings, new { materialId = material.Id });
        Task<HttpResponseMessage> EditAsync() => SendAsync(writer, HttpMethod.Patch, target, new { name = "Changed" }, Tag(before));

        var first = listingFirst ? ListAsync() : EditAsync();
        Task<HttpResponseMessage> second;
        try
        {
            await gate.FirstStatementFinished.WaitAsync(TimeSpan.FromSeconds(10));
            second = listingFirst ? EditAsync() : ListAsync();
            await gate.SecondLockAttempted.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(second.IsCompleted);
        }
        finally
        {
            gate.Release();
        }

        var firstResponse = await first.WaitAsync(TimeSpan.FromSeconds(10));
        var secondResponse = await second.WaitAsync(TimeSpan.FromSeconds(10));
        if (listingFirst)
        {
            Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
            await ErrorAsync(secondResponse, HttpStatusCode.Conflict,
                renameCategory ? MaterialCatalogErrorCodes.CategoryReferenced : MaterialCatalogErrorCodes.MaterialReferenced,
                requireNoStore: false);
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
            Assert.Equal(HttpStatusCode.Created, secondResponse.StatusCode);
        }
    }

    [PostgresFact]
    public async Task Two_listings_cannot_claim_the_same_normalized_sku_concurrently()
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var (a, b) = await MaterialsAsync();
        using var factory = new MaterialCatalogApiFactory(_auth);
        using var client = await ClientAsync(factory, owner);
        await CreateProfileAsync(client);
        var first = await client.PostAsJsonAsync(Listings, new { materialId = a.Id });
        var second = await client.PostAsJsonAsync(Listings, new { materialId = b.Id });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);

        var results = await Task.WhenAll(
            SendAsync(client, HttpMethod.Patch, first.Headers.Location!.OriginalString, new { supplierProductCode = "É" }, Tag(first)),
            SendAsync(client, HttpMethod.Patch, second.Headers.Location!.OriginalString, new { supplierProductCode = "é" }, Tag(second)));
        Assert.Single(results, result => result.StatusCode == HttpStatusCode.OK);
        await ErrorAsync(Assert.Single(results, result => result.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict, "SUPPLIER_SKU_EXISTS");

        // Lowercase keys use code-point equality without Unicode normalization.
        var retry = results[0].StatusCode == HttpStatusCode.Conflict ? first : second;
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Patch, retry.Headers.Location!.OriginalString,
            new { supplierProductCode = "e\u0301" }, Tag(retry))).StatusCode);
    }

    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Deactivation_and_listing_creation_serialize_without_losing_retained_data(bool listingFirst)
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var (material, _) = await MaterialsAsync();
        var gate = new WriteGate(listingFirst ? "INSERT INTO supplier_materials" : "UPDATE suppliers ",
            "FROM public.suppliers", listingFirst ? "FOR UPDATE" : "FOR NO KEY UPDATE");
        using var factory = new MaterialCatalogApiFactory(_auth, contextFactory: new ObservedContextFactory(fixture, gate));
        using var client = await ClientAsync(factory, owner);
        var profile = await CreateProfileAsync(client);
        Task<HttpResponseMessage> ListAsync() => client.PostAsJsonAsync(Listings,
            new { materialId = material.Id, availabilityStatus = "UNAVAILABLE" });
        Task<HttpResponseMessage> DeactivateAsync() => client.PostAsJsonAsync(Profile + "/deactivate",
            new { expectedSupplierRevision = Token(profile) });

        var first = listingFirst ? ListAsync() : DeactivateAsync();
        Task<HttpResponseMessage> second;
        try
        {
            await gate.FirstStatementFinished.WaitAsync(TimeSpan.FromSeconds(10));
            second = listingFirst ? DeactivateAsync() : ListAsync();
            await gate.SecondLockAttempted.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(second.IsCompleted);
        }
        finally
        {
            gate.Release();
        }
        var firstResponse = await first.WaitAsync(TimeSpan.FromSeconds(10));
        var secondResponse = await second.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(HttpStatusCode.OK, (listingFirst ? secondResponse : firstResponse).StatusCode);
        if (listingFirst)
            Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        else
            await ErrorAsync(secondResponse, HttpStatusCode.Conflict, "SUPPLIER_INACTIVE");

        var data = (await BodyAsync(await client.GetAsync(Listings))).GetProperty("data").EnumerateArray();
        if (listingFirst)
            Assert.Equal("UNAVAILABLE", Assert.Single(data).GetProperty("availabilityStatus").GetString());
        else
            Assert.Empty(data);
    }

    [PostgresFact]
    public async Task Listing_restarts_with_a_fresh_lock_order_after_concurrent_category_move()
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var buyer = await UserAsync(OrganizationType.ConstructionCompany, RoleCodes.ProcurementOfficer);
        var (material, _) = await MaterialsAsync();
        var destination = MaterialCategory.Create("Destination category");
        await using (var db = fixture.CreateContext())
        {
            db.Add(destination);
            await db.SaveChangesAsync();
        }
        var gate = new WriteGate("UPDATE materials ", "FROM public.material_categories", "FOR KEY SHARE");
        using var factory = new MaterialCatalogApiFactory(_auth, contextFactory: new ObservedContextFactory(fixture, gate));
        using var seller = await ClientAsync(factory, owner);
        using var writer = await ClientAsync(factory, buyer);
        await CreateProfileAsync(seller);
        var target = $"/api/v1/materials/{material.Id:D}";
        var before = await writer.GetAsync(target);

        var moved = SendAsync(writer, HttpMethod.Patch, target, new { materialCategoryId = destination.Id }, Tag(before));
        Task<HttpResponseMessage> created;
        try
        {
            await gate.FirstStatementFinished.WaitAsync(TimeSpan.FromSeconds(10));
            created = seller.PostAsJsonAsync(Listings, new { materialId = material.Id });
            await gate.SecondLockAttempted.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(created.IsCompleted);
        }
        finally
        {
            gate.Release();
        }

        Assert.Equal(HttpStatusCode.OK, (await moved.WaitAsync(TimeSpan.FromSeconds(10))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await created.WaitAsync(TimeSpan.FromSeconds(10))).StatusCode);
        Assert.Equal(2, gate.MatchingLockAttempts);
        var listings = await BodyAsync(await seller.GetAsync(Listings + $"?materialCategoryId={destination.Id:D}"));
        Assert.Single(listings.GetProperty("data").EnumerateArray());
    }

    [PostgresFact]
    public async Task Openapi_documents_all_twelve_supplier_operations_and_their_transport()
    {
        using var factory = new MaterialCatalogApiFactory(_auth, environment: "Development");
        using var client = factory.Client();
        var document = await BodyAsync(await client.GetAsync("/openapi/v1.json"));
        var supplierPaths = document.GetProperty("paths").EnumerateObject()
            .Where(path => path.Name.StartsWith(Directory, StringComparison.Ordinal)).ToArray();
        Assert.Equal(12, supplierPaths.Sum(path => path.Value.EnumerateObject().Count()));
        var profile = Assert.Single(supplierPaths, path => path.Name == Profile).Value;
        var patch = profile.GetProperty("patch");
        Assert.Contains(patch.GetProperty("parameters").EnumerateArray(), parameter =>
            parameter.GetProperty("name").GetString() == "If-Match");
        Assert.True(patch.GetProperty("requestBody").GetProperty("required").GetBoolean());
        Assert.True(profile.GetProperty("get").GetProperty("responses").GetProperty("200")
            .GetProperty("headers").TryGetProperty("ETag", out _));
        Assert.All(supplierPaths, path => Assert.False(path.Value.TryGetProperty("delete", out _)));
    }

    private async Task<User> UserAsync(OrganizationType? type, string roleCode, Guid? organizationId = null,
        string? additionalRole = null)
    {
        await using var db = fixture.CreateContext();
        async Task<Role> RoleAsync(string code) =>
            await db.Roles.SingleOrDefaultAsync(row => row.Code == code) ?? Role.Create(code, code);

        var role = await RoleAsync(roleCode);
        var email = $"{Guid.NewGuid():N}@example.test";
        if (type is null)
        {
            var administrator = User.CreatePlatformAdministrator("Fixture Administrator", email, Hash,
                UserStatus.Active, role, TimeProvider.System);
            db.Add(administrator);
            await db.SaveChangesAsync();
            return administrator;
        }

        var organization = organizationId is Guid id
            ? await db.Organizations.SingleAsync(row => row.Id == id)
            : Organization.Create("Supplier API fixture", type.Value, OrganizationStatus.Active, TimeProvider.System);
        if (organizationId is null) db.Add(organization);
        var user = User.CreateBusinessUser(organization, "Fixture User", email, Hash, UserStatus.Active, TimeProvider.System);
        user.AssignRole(role, TimeProvider.System);
        if (additionalRole is not null) user.AssignRole(await RoleAsync(additionalRole), TimeProvider.System);
        db.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private async Task<(Material, Material)> MaterialsAsync()
    {
        var category = MaterialCategory.Create("Fixture category");
        var first = Material.Create(category.Id, "Alpha", "unit", null);
        var second = Material.Create(category.Id, "Beta", "unit", null);
        await using var db = fixture.CreateContext();
        db.AddRange(category, first, second);
        await db.SaveChangesAsync();
        return (first, second);
    }

    private async Task<HttpClient> ClientAsync(MaterialCatalogApiFactory factory, User user)
    {
        var client = factory.Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await _auth.LoginAsync(user.Email)).Secret);
        return client;
    }

    private static async Task<HttpResponseMessage> CreateProfileAsync(HttpClient client, string name = "Fixture Profile")
    {
        var response = await client.PostAsJsonAsync(Profile, new { companyName = name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return response;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object body,
        string? tag = null, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        if (tag is not null) request.Headers.TryAddWithoutValidation("If-Match", tag);
        return await client.SendAsync(request, ct);
    }

    private static async Task SetCsrfAsync(HttpClient client)
    {
        var body = await BodyAsync(await client.GetAsync("/api/v1/auth/csrf"));
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", body.GetProperty("requestToken").GetString());
    }

    private static async Task ErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code, bool requireNoStore = true)
    {
        Assert.Equal(status, response.StatusCode);
        if (requireNoStore) Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(code, (await BodyAsync(response)).GetProperty("code").GetString());
    }

    private static string Tag(HttpResponseMessage response) => response.Headers.ETag!.Tag;
    private static string Token(HttpResponseMessage response) => Tag(response)[1..^1];
    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsByteArrayAsync());
    private static string[] Keys(JsonElement value) => value.EnumerateObject().Select(property => property.Name)
        .Order(StringComparer.Ordinal).ToArray();

    private sealed class ObservedContextFactory(PostgresFixture fixture, IInterceptor interceptor) : IDbContextFactory<BuildProDbContext>
    {
        public BuildProDbContext CreateDbContext() => new(new DbContextOptionsBuilder<BuildProDbContext>()
            .UseNpgsql(fixture.ConnectionString).AddInterceptors(interceptor).Options);
    }

    private BuildProDbContext Db() => fixture.CreateContext();
    private ObservedContextFactory Observe(IInterceptor interceptor) => new(fixture, interceptor);

    private sealed class WriteGate(string firstStatement, string secondTable, string secondLock,
        bool holdBeforeSecondLock = false) : DbCommandInterceptor
    {
        private readonly TaskCompletionSource<int> _firstFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<int> _secondAttempted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _matchingLockAttempts;
        private int _observeSecondLock = holdBeforeSecondLock ? 0 : 1;

        public int MatchingLockAttempts => Volatile.Read(ref _matchingLockAttempts);
        public Task<int> FirstStatementFinished => _firstFinished.Task;
        public Task<int> SecondLockAttempted => _secondAttempted.Task;
        public void ObserveSecondLock() => Volatile.Write(ref _observeSecondLock, 1);
        public void Release() => _release.TrySetResult();

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Volatile.Read(ref _observeSecondLock) != 0 &&
                command.CommandText.Contains(secondTable, StringComparison.Ordinal) &&
                command.CommandText.Contains(secondLock, StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _matchingLockAttempts);
                if (_secondAttempted.TrySetResult(((NpgsqlConnection)command.Connection!).ProcessID) && holdBeforeSecondLock)
                    await _release.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }
            return result;
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith(firstStatement, StringComparison.Ordinal) &&
                _firstFinished.TrySetResult(((NpgsqlConnection)command.Connection!).ProcessID))
                await _release.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return result;
        }
    }
}
