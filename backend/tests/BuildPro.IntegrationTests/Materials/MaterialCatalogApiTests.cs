using System.Data;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BuildPro.Api.Authentication;
using BuildPro.Application.Authentication;
using BuildPro.Application.Materials;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.Materials;
using BuildPro.Infrastructure.Persistence;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildPro.IntegrationTests.Materials;

[Collection("PostgreSQL")]
public sealed class MaterialCatalogApiTests(PostgresFixture fixture)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [PostgresFact]
    public async Task Sec08_role_matrix_is_enforced_for_mobile_bearer_requests()
    {
        var harness = new AuthenticationHarness(fixture);
        var actors = new[]
        {
            (RoleCodes.Manager, "manager@example.test", true, false, false),
            (RoleCodes.SiteEngineer, "engineer@example.test", true, false, false),
            (RoleCodes.ProcurementOfficer, "procurement@example.test", true, true, false),
            (RoleCodes.Supplier, "supplier@example.test", true, false, false),
            (RoleCodes.SystemAdministrator, "administrator@example.test", false, false, true)
        };
        foreach (var actor in actors)
        {
            await harness.SeedAsync(actor.Item2, actor.Item1, platform: actor.Item5);
        }

        using var factory = new MaterialCatalogApiFactory(harness);
        Guid patchCategoryId;
        EntityTagHeaderValue patchEtag;
        using (var procurement = factory.Client())
        {
            await UseBearerAsync(procurement, harness, "procurement@example.test");
            var created = await procurement.PostAsJsonAsync("/api/v1/material-categories", new { name = "Patch target" });
            patchCategoryId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialCategoryId").GetGuid();
            patchEtag = created.Headers.ETag!;
        }
        using (var anonymous = factory.Client())
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await anonymous.GetAsync("/api/v1/material-categories")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await anonymous.PostAsJsonAsync("/api/v1/material-categories", new { name = "Anonymous" })).StatusCode);
        }

        foreach (var (role, email, canRead, canManage, _) in actors)
        {
            using var client = factory.Client();
            await UseBearerAsync(client, harness, email);
            Assert.Equal(canRead ? HttpStatusCode.OK : HttpStatusCode.Forbidden,
                (await client.GetAsync("/api/v1/material-categories")).StatusCode);
            Assert.Equal(canManage ? HttpStatusCode.Created : HttpStatusCode.Forbidden,
                (await client.PostAsJsonAsync("/api/v1/material-categories", new { name = role })).StatusCode);
            using var patch = Patch($"/api/v1/material-categories/{patchCategoryId}", patchEtag,
                new { name = "Patch target changed" });
            Assert.Equal(canManage ? HttpStatusCode.OK : HttpStatusCode.Forbidden,
                (await client.SendAsync(patch)).StatusCode);
        }
    }

    [PostgresFact]
    public async Task Cookie_writes_require_csrf_while_mobile_bearer_writes_do_not()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);

        using (var web = factory.Client())
        {
            await CsrfAsync(web);
            Assert.Equal(HttpStatusCode.OK,
                (await web.PostAsJsonAsync("/api/v1/auth/login", Credentials())).StatusCode);
            web.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            Assert.Equal(HttpStatusCode.BadRequest,
                (await web.PostAsJsonAsync("/api/v1/material-categories", new { name = "Blocked" })).StatusCode);
            await CsrfAsync(web);
            var created = await web.PostAsJsonAsync("/api/v1/material-categories", new { name = "Cookie category" });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var categoryId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialCategoryId").GetGuid();
            web.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            using var blockedPatch = Patch($"/api/v1/material-categories/{categoryId}", created.Headers.ETag!, new { name = "Blocked patch" });
            Assert.Equal(HttpStatusCode.BadRequest, (await web.SendAsync(blockedPatch)).StatusCode);
            await CsrfAsync(web);
            using var allowedPatch = Patch($"/api/v1/material-categories/{categoryId}", created.Headers.ETag!, new { name = "Cookie changed" });
            Assert.Equal(HttpStatusCode.OK, (await web.SendAsync(allowedPatch)).StatusCode);
        }

        using var mobile = factory.Client();
        await UseBearerAsync(mobile, harness);
        Assert.Equal(HttpStatusCode.Created,
            (await mobile.PostAsJsonAsync("/api/v1/material-categories", new { name = "Bearer category" })).StatusCode);
    }

    [PostgresFact]
    public async Task Patch_persists_changes_preserves_no_op_xmin_and_rejects_stale_etags()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        var observer = new MaterialCatalogCommandObserver();
        using var factory = new MaterialCatalogApiFactory(harness,
            contextFactory: new MaterialCatalogContextFactory(fixture, observer));
        using var client = factory.Client();
        await UseBearerAsync(client, harness);
        var createdCategory = await client.PostAsJsonAsync("/api/v1/material-categories", new { name = "Metals" });
        var categoryId = (await createdCategory.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialCategoryId").GetGuid();
        var originalEtag = createdCategory.Headers.ETag!;
        await using (var db = fixture.CreateContext())
        {
            var xmin = await db.MaterialCategories.Where(x => x.Id == categoryId).Select(x => EF.Property<uint>(x, "xmin")).SingleAsync();
            using var noOp = Patch($"/api/v1/material-categories/{categoryId}", originalEtag, new { name = "  Metals  " });
            var response = await client.SendAsync(noOp);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(originalEtag, response.Headers.ETag);
            Assert.Equal(xmin, await db.MaterialCategories.Where(x => x.Id == categoryId).Select(x => EF.Property<uint>(x, "xmin")).SingleAsync());
            Assert.Equal(0, observer.CatalogUpdates);
        }
        using var rename = Patch($"/api/v1/material-categories/{categoryId}", originalEtag, new { name = "Structural Metals" });
        var renamed = await client.SendAsync(rename);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.NotEqual(originalEtag, renamed.Headers.ETag);
        uint renamedXmin;
        await using (var beforeStale = fixture.CreateContext())
        {
            renamedXmin = await beforeStale.MaterialCategories.AsNoTracking()
                .Where(x => x.Id == categoryId)
                .Select(x => EF.Property<uint>(x, "xmin"))
                .SingleAsync();
        }
        var updatesBeforeStale = observer.CatalogUpdates;
        using var stale = Patch($"/api/v1/material-categories/{categoryId}", originalEtag, new { name = "Stale" });
        await AssertProblemAsync(await client.SendAsync(stale), HttpStatusCode.PreconditionFailed, MaterialCatalogErrorCodes.PreconditionFailed);
        Assert.Equal(updatesBeforeStale, observer.CatalogUpdates);
        await using (var afterStale = fixture.CreateContext())
        {
            var persisted = await afterStale.MaterialCategories.AsNoTracking()
                .Where(x => x.Id == categoryId)
                .Select(x => new { x.Name, Xmin = EF.Property<uint>(x, "xmin") })
                .SingleAsync();
            Assert.Equal("Structural Metals", persisted.Name);
            Assert.Equal(renamedXmin, persisted.Xmin);
        }
        var current = await client.GetAsync($"/api/v1/material-categories/{categoryId}");
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.Equal(renamed.Headers.ETag, current.Headers.ETag);
        var materialCreated = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = categoryId, name = "Rebar", defaultUnit = "ton", specification = "Grade 60" });
        var materialId = (await materialCreated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialId").GetGuid();
        using var clear = Patch($"/api/v1/materials/{materialId}", materialCreated.Headers.ETag!, new { specification = (string?)null });
        var cleared = await client.SendAsync(clear);
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await cleared.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("specification").ValueKind);
        Assert.NotEqual(materialCreated.Headers.ETag, cleared.Headers.ETag);
    }

    [PostgresFact]
    public async Task Concurrent_patches_with_one_etag_allow_exactly_one_update()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        using var first = factory.Client();
        using var second = factory.Client();
        await UseBearerAsync(first, harness);
        await UseBearerAsync(second, harness);
        var created = await first.PostAsJsonAsync("/api/v1/material-categories", new { name = "Concurrent" });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialCategoryId").GetGuid();
        var etag = created.Headers.ETag!;
        var responses = await Task.WhenAll(
            first.SendAsync(Patch($"/api/v1/material-categories/{id}", etag, new { name = "First" })),
            second.SendAsync(Patch($"/api/v1/material-categories/{id}", etag, new { name = "Second" })));
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.PreconditionFailed);
    }

    [PostgresFact]
    public async Task Retained_supplier_listing_blocks_material_and_category_semantic_updates()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        using var client = factory.Client();
        await UseBearerAsync(client, harness);

        var createdCategory = await client.PostAsJsonAsync("/api/v1/material-categories",
            new { name = "Reference guard category" });
        Assert.Equal(HttpStatusCode.Created, createdCategory.StatusCode);
        var categoryId = (await createdCategory.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("materialCategoryId").GetGuid();
        var createdMaterial = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = categoryId, name = "Referenced", defaultUnit = "unit" });
        Assert.Equal(HttpStatusCode.Created, createdMaterial.StatusCode);
        var materialId = (await createdMaterial.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("materialId").GetGuid();
        var unreferenced = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = categoryId, name = "Unreferenced", defaultUnit = "unit" });
        Assert.Equal(HttpStatusCode.Created, unreferenced.StatusCode);
        var freeId = (await unreferenced.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("materialId").GetGuid();

        var organization = Organization.Create("Supplier organization", OrganizationType.Supplier,
            OrganizationStatus.Active, TimeProvider.System);
        var supplier = Supplier.Create(organization.Id, "Listed supplier");
        var listing = SupplierMaterial.Create(supplier.Id, materialId, null,
            SupplierAvailabilityStatus.Unavailable, null);
        supplier.Deactivate(); // Neither status removes the retained reference.
        await using (var seed = fixture.CreateContext())
        {
            seed.AddRange(organization, supplier, listing);
            await seed.SaveChangesAsync();
        }

        using var blockedMaterial = Patch($"/api/v1/materials/{materialId}",
            createdMaterial.Headers.ETag!, new { name = "Prohibited rename" });
        await AssertProblemAsync(await client.SendAsync(blockedMaterial),
            HttpStatusCode.Conflict, MaterialCatalogErrorCodes.MaterialReferenced);

        using var blockedCategory = Patch($"/api/v1/material-categories/{categoryId}",
            createdCategory.Headers.ETag!, new { name = "Prohibited category rename" });
        await AssertProblemAsync(await client.SendAsync(blockedCategory),
            HttpStatusCode.Conflict, MaterialCatalogErrorCodes.CategoryReferenced);

        using var allowed = Patch($"/api/v1/materials/{freeId}",
            unreferenced.Headers.ETag!, new { name = "Allowed rename" });
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(allowed)).StatusCode);
    }

    [PostgresFact]
    public async Task Unknown_inbound_material_fk_fails_closed_without_modifying_the_material()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        using var client = factory.Client();
        await UseBearerAsync(client, harness);
        var categoryId = await CreateCategoryAsync(client, "Coverage");
        var created = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = categoryId, name = "Original", defaultUnit = "unit" });
        var materialId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialId").GetGuid();

        await using var db = fixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE material_reference_guard_probe (
                probe_id uuid PRIMARY KEY,
                material_id uuid NOT NULL REFERENCES materials(material_id) ON DELETE RESTRICT
            )
            """);
        try
        {
            using var patch = Patch($"/api/v1/materials/{materialId}", created.Headers.ETag!, new { name = "Changed" });
            var response = await client.SendAsync(patch);
            await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, MaterialCatalogErrorCodes.Unavailable);
            Assert.Equal("Original", await db.Materials.Where(x => x.Id == materialId).Select(x => x.Name).SingleAsync());
            Assert.DoesNotContain("material_reference_guard_probe", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("DROP TABLE material_reference_guard_probe");
        }
    }

    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Structurally_mismatched_known_material_fk_fails_closed(bool supplierReference)
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        using var client = factory.Client();
        await UseBearerAsync(client, harness);
        var categoryId = await CreateCategoryAsync(client, "Structural coverage");
        using var created = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = categoryId, name = "Original", defaultUnit = "unit" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var materialId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialId").GetGuid();

        const string supplierPrefix = """
            ALTER TABLE public.supplier_materials
                DROP CONSTRAINT fk_supplier_materials_materials,
                ADD CONSTRAINT fk_supplier_materials_materials
                FOREIGN KEY (material_id) REFERENCES public.materials (material_id)
            """;
        const string requestPrefix = """
            ALTER TABLE public.material_request_items
                DROP CONSTRAINT fk_material_request_items_materials,
                ADD CONSTRAINT fk_material_request_items_materials
                FOREIGN KEY (material_id) REFERENCES public.materials (material_id)
            """;
        var standard = (supplierReference ? supplierPrefix : requestPrefix) + " ON DELETE RESTRICT";
        var mismatched = supplierReference ? supplierPrefix + " ON DELETE CASCADE" : standard + " NOT VALID";
        await using var db = fixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(mismatched);
        try
        {
            using var patch = Patch($"/api/v1/materials/{materialId}", created.Headers.ETag!, new { name = "Changed" });
            using var denied = await client.SendAsync(patch);
            await AssertProblemAsync(denied, HttpStatusCode.ServiceUnavailable, MaterialCatalogErrorCodes.Unavailable);
            Assert.Equal("Original", await db.Materials.Where(x => x.Id == materialId).Select(x => x.Name).SingleAsync());
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync(standard);
        }
        using var safe = Patch($"/api/v1/materials/{materialId}", created.Headers.ETag!, new { name = "Allowed" });
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(safe)).StatusCode);
    }

    [PostgresFact]
    public async Task Concurrent_category_moves_and_rename_create_complete_without_deadlock_and_keep_etags_consistent()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        using var first = factory.Client();
        using var second = factory.Client();
        await UseBearerAsync(first, harness);
        await UseBearerAsync(second, harness);
        var left = await first.PostAsJsonAsync("/api/v1/material-categories", new { name = "Left" });
        var right = await first.PostAsJsonAsync("/api/v1/material-categories", new { name = "Right" });
        var leftId = (await left.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialCategoryId").GetGuid();
        var rightId = (await right.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialCategoryId").GetGuid();
        var firstMaterial = await first.PostAsJsonAsync("/api/v1/materials", new { materialCategoryId = leftId, name = "A", defaultUnit = "unit" });
        var secondMaterial = await first.PostAsJsonAsync("/api/v1/materials", new { materialCategoryId = rightId, name = "B", defaultUnit = "unit" });
        var firstId = (await firstMaterial.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialId").GetGuid();
        var secondId = (await secondMaterial.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialId").GetGuid();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var moves = await Task.WhenAll(
            first.SendAsync(Patch($"/api/v1/materials/{firstId}", firstMaterial.Headers.ETag!, new { materialCategoryId = rightId }), timeout.Token),
            second.SendAsync(Patch($"/api/v1/materials/{secondId}", secondMaterial.Headers.ETag!, new { materialCategoryId = leftId }), timeout.Token));
        Assert.All(moves, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

        var renameTask = first.SendAsync(Patch($"/api/v1/material-categories/{rightId}", right.Headers.ETag!, new { name = "Renamed Right" }), timeout.Token);
        var createTask = second.PostAsJsonAsync("/api/v1/materials", new { materialCategoryId = rightId, name = "C", defaultUnit = "unit" }, timeout.Token);
        var rename = await renameTask;
        var created = await createTask;
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createdBody = await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: timeout.Token);
        var createdId = createdBody.GetProperty("materialId").GetGuid();
        var detail = await first.GetAsync($"/api/v1/materials/{createdId}", timeout.Token);
        Assert.Equal("Renamed Right", (await detail.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: timeout.Token))
            .GetProperty("materialCategoryName").GetString());
        if (createdBody.GetProperty("materialCategoryName").GetString() == "Renamed Right")
            Assert.Equal(created.Headers.ETag, detail.Headers.ETag);
        else
            Assert.NotEqual(created.Headers.ETag, detail.Headers.ETag);
    }

    [PostgresFact]
    public async Task Patch_maps_normalized_category_and_material_duplicates_to_conflict()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        using var client = factory.Client();
        await UseBearerAsync(client, harness);
        var firstCategory = await client.PostAsJsonAsync("/api/v1/material-categories", new { name = "Concrete" });
        var secondCategory = await client.PostAsJsonAsync("/api/v1/material-categories", new { name = "Steel" });
        var firstCategoryId = (await firstCategory.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialCategoryId").GetGuid();
        var secondCategoryId = (await secondCategory.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialCategoryId").GetGuid();
        using var categoryConflict = Patch($"/api/v1/material-categories/{secondCategoryId}", secondCategory.Headers.ETag!, new { name = "concrete" });
        await AssertProblemAsync(await client.SendAsync(categoryConflict), HttpStatusCode.Conflict, MaterialCatalogErrorCodes.CategoryNameConflict);
        var firstMaterial = await client.PostAsJsonAsync("/api/v1/materials", new { materialCategoryId = firstCategoryId, name = "Ready Mix", defaultUnit = "unit" });
        var secondMaterial = await client.PostAsJsonAsync("/api/v1/materials", new { materialCategoryId = firstCategoryId, name = "Aggregate", defaultUnit = "unit" });
        var secondMaterialId = (await secondMaterial.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialId").GetGuid();
        using var materialConflict = Patch($"/api/v1/materials/{secondMaterialId}", secondMaterial.Headers.ETag!, new { name = "ready mix" });
        await AssertProblemAsync(await client.SendAsync(materialConflict), HttpStatusCode.Conflict, MaterialCatalogErrorCodes.MaterialNameConflict);
        Assert.NotNull(firstMaterial.Headers.ETag);
    }

    [PostgresFact]
    public async Task Create_contract_maps_validation_conflict_missing_category_and_json_failures()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        using var client = factory.Client();
        await UseBearerAsync(client, harness);

        var categoryResponse = await client.PostAsJsonAsync("/api/v1/material-categories", new { name = "Cement" });
        Assert.Equal(HttpStatusCode.Created, categoryResponse.StatusCode);
        var category = await categoryResponse.Content.ReadFromJsonAsync<JsonElement>();
        var categoryId = category.GetProperty("materialCategoryId").GetGuid();
        Assert.Equal($"/api/v1/material-categories/{categoryId}", categoryResponse.Headers.Location?.OriginalString);
        Assert.NotNull(categoryResponse.Headers.ETag);

        var duplicate = await client.PostAsJsonAsync("/api/v1/material-categories", new { name = "cement" });
        await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, MaterialCatalogErrorCodes.CategoryNameConflict);
        var invalidUnit = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = categoryId, name = "Portland", defaultUnit = "bag\n" });
        await AssertProblemAsync(invalidUnit, HttpStatusCode.UnprocessableEntity,
            MaterialCatalogErrorCodes.ValidationFailed, "defaultUnit");
        var missingCategory = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = Guid.CreateVersion7(), name = "Portland", defaultUnit = "bag" });
        await AssertProblemAsync(missingCategory, HttpStatusCode.UnprocessableEntity,
            MaterialCatalogErrorCodes.CategoryInvalid, "materialCategoryId");

        foreach (var json in new[]
        {
            "{",
            "[]",
            "{\"name\":\"A\",\"name\":\"B\"}",
            "{\"name\":\"A\",\"organizationId\":\"" + Guid.CreateVersion7() + "\"}"
        })
        {
            var response = await client.PostAsync("/api/v1/material-categories",
                new StringContent(json, Encoding.UTF8, "application/json"));
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, MaterialCatalogErrorCodes.InvalidRequest);
        }

        await AssertProblemAsync(
            await client.PostAsync("/api/v1/material-categories", new StringContent("name=Cement")),
            HttpStatusCode.UnsupportedMediaType, MaterialCatalogErrorCodes.UnsupportedMediaType);

        var oversized = await client.PostAsync("/api/v1/material-categories",
            new StringContent("{\"name\":\"" + new string('a', 16_385) + "\"}", Encoding.UTF8,
                "application/json"));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversized.StatusCode);
    }

    [PostgresFact]
    public async Task Embedded_null_is_rejected_before_catalog_access_and_patch_preserves_state()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        var observer = new MaterialCatalogCommandObserver();
        using var factory = new MaterialCatalogApiFactory(harness,
            contextFactory: new MaterialCatalogContextFactory(fixture, observer));
        using var client = factory.Client();
        await UseBearerAsync(client, harness);

        await AssertProblemAsync(
            await client.PostAsJsonAsync("/api/v1/material-categories", new { name = "Ce\0ment" }),
            HttpStatusCode.UnprocessableEntity, MaterialCatalogErrorCodes.ValidationFailed, "name");

        var category = await client.PostAsJsonAsync("/api/v1/material-categories", new { name = "Cement" });
        var categoryId = (await category.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("materialCategoryId").GetGuid();
        await AssertProblemAsync(
            await client.PostAsJsonAsync("/api/v1/materials",
                new { materialCategoryId = categoryId, name = "Port\0land", defaultUnit = "bag" }),
            HttpStatusCode.UnprocessableEntity, MaterialCatalogErrorCodes.ValidationFailed, "name");
        await AssertProblemAsync(
            await client.PostAsJsonAsync("/api/v1/materials",
                new { materialCategoryId = categoryId, name = "Portland", defaultUnit = "bag", specification = "Type\0 I" }),
            HttpStatusCode.UnprocessableEntity, MaterialCatalogErrorCodes.ValidationFailed, "specification");

        var material = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = categoryId, name = "Portland", defaultUnit = "bag", specification = "Type I" });
        var materialId = (await material.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("materialId").GetGuid();

        uint categoryXmin;
        uint materialXmin;
        await using (var before = fixture.CreateContext())
        {
            categoryXmin = await before.MaterialCategories.Where(value => value.Id == categoryId)
                .Select(value => EF.Property<uint>(value, "xmin")).SingleAsync();
            materialXmin = await before.Materials.Where(value => value.Id == materialId)
                .Select(value => EF.Property<uint>(value, "xmin")).SingleAsync();
        }

        var updatesBefore = observer.CatalogUpdates;
        using var categoryPatch = Patch($"/api/v1/material-categories/{categoryId}", category.Headers.ETag!,
            new { name = "Ce\0ment" });
        await AssertProblemAsync(await client.SendAsync(categoryPatch), HttpStatusCode.UnprocessableEntity,
            MaterialCatalogErrorCodes.ValidationFailed, "name");
        using var materialNamePatch = Patch($"/api/v1/materials/{materialId}", material.Headers.ETag!,
            new { name = "Port\0land" });
        await AssertProblemAsync(await client.SendAsync(materialNamePatch), HttpStatusCode.UnprocessableEntity,
            MaterialCatalogErrorCodes.ValidationFailed, "name");
        using var materialSpecificationPatch = Patch($"/api/v1/materials/{materialId}", material.Headers.ETag!,
            new { specification = "Type\0 II" });
        await AssertProblemAsync(await client.SendAsync(materialSpecificationPatch),
            HttpStatusCode.UnprocessableEntity, MaterialCatalogErrorCodes.ValidationFailed, "specification");
        Assert.Equal(updatesBefore, observer.CatalogUpdates);

        await AssertProblemAsync(await client.GetAsync("/api/v1/material-categories?search=%00"),
            HttpStatusCode.BadRequest, MaterialCatalogErrorCodes.InvalidRequest, "search");
        await AssertProblemAsync(await client.GetAsync("/api/v1/materials?search=%00"),
            HttpStatusCode.BadRequest, MaterialCatalogErrorCodes.InvalidRequest, "search");

        await using (var after = fixture.CreateContext())
        {
            var persistedCategory = await after.MaterialCategories.AsNoTracking()
                .Where(value => value.Id == categoryId)
                .Select(value => new { value.Name, Xmin = EF.Property<uint>(value, "xmin") }).SingleAsync();
            var persistedMaterial = await after.Materials.AsNoTracking()
                .Where(value => value.Id == materialId)
                .Select(value => new
                {
                    value.Name,
                    value.Specification,
                    Xmin = EF.Property<uint>(value, "xmin")
                }).SingleAsync();
            Assert.Equal("Cement", persistedCategory.Name);
            Assert.Equal(categoryXmin, persistedCategory.Xmin);
            Assert.Equal("Portland", persistedMaterial.Name);
            Assert.Equal("Type I", persistedMaterial.Specification);
            Assert.Equal(materialXmin, persistedMaterial.Xmin);
        }

        var categoryDetail = await client.GetAsync($"/api/v1/material-categories/{categoryId}");
        var materialDetail = await client.GetAsync($"/api/v1/materials/{materialId}");
        Assert.Equal(category.Headers.ETag, categoryDetail.Headers.ETag);
        Assert.Equal(material.Headers.ETag, materialDetail.Headers.ETag);
    }

    [PostgresFact]
    public async Task Material_reads_support_literal_search_filter_pagination_and_stable_sorting()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        using var client = factory.Client();
        await UseBearerAsync(client, harness);

        var percentCategory = await CreateCategoryAsync(client, "50% Mixes");
        var steelCategory = await CreateCategoryAsync(client, "Steel");
        await CreateMaterialAsync(client, percentCategory, "10% Blend", "bag", null);
        var rebarId = await CreateMaterialAsync(client, steelCategory, "Rebar", "ton", "Grade 60");
        await CreateMaterialAsync(client, steelCategory, "Angle", "m", null);

        var literal = await client.GetFromJsonAsync<JsonElement>(
            "/api/v1/materials?search=%25&page=1&pageSize=25&sort=name&direction=asc");
        Assert.Single(literal.GetProperty("data").EnumerateArray());
        Assert.Equal("10% Blend", literal.GetProperty("data")[0].GetProperty("name").GetString());

        var firstPage = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/materials?materialCategoryId={steelCategory}&page=1&pageSize=1&sort=categoryName&direction=asc");
        Assert.Equal(2, firstPage.GetProperty("page").GetProperty("totalItems").GetInt64());
        Assert.Equal(2, firstPage.GetProperty("page").GetProperty("totalPages").GetInt64());
        Assert.Equal("Angle", firstPage.GetProperty("data")[0].GetProperty("name").GetString());

        var detail = await client.GetAsync($"/api/v1/materials/{rebarId}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.NotNull(detail.Headers.ETag);
        Assert.False(detail.Headers.ETag.IsWeak);
        var material = await detail.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Grade 60", material.GetProperty("specification").GetString());
        await AssertProblemAsync(await client.GetAsync($"/api/v1/materials/{Guid.CreateVersion7()}"),
            HttpStatusCode.NotFound, MaterialCatalogErrorCodes.ResourceNotFound);
        await AssertProblemAsync(await client.GetAsync("/api/v1/materials/not-a-guid"),
            HttpStatusCode.BadRequest, MaterialCatalogErrorCodes.InvalidRequest);
        await AssertProblemAsync(await client.GetAsync("/api/v1/materials?pageSize=101"),
            HttpStatusCode.BadRequest, MaterialCatalogErrorCodes.InvalidRequest, "pageSize");
    }

    [PostgresFact]
    public async Task Concurrent_normalized_create_returns_one_created_and_one_conflict()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness);
        var first = factory.Client();
        var second = factory.Client();
        await UseBearerAsync(first, harness);
        await UseBearerAsync(second, harness);
        var categoryId = await CreateCategoryAsync(first, "Concrete");

        var responses = await Task.WhenAll(
            first.PostAsJsonAsync("/api/v1/materials",
                new { materialCategoryId = categoryId, name = "Ready Mix", defaultUnit = "m³" }),
            second.PostAsJsonAsync("/api/v1/materials",
                new { materialCategoryId = categoryId, name = "ready mix", defaultUnit = "m³" }));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        await AssertProblemAsync(conflict, HttpStatusCode.Conflict, MaterialCatalogErrorCodes.MaterialNameConflict);
        first.Dispose();
        second.Dispose();
    }

    [PostgresFact]
    public async Task Creation_waiting_on_concurrent_role_revocation_is_denied_without_a_write()
    {
        var harness = new AuthenticationHarness(fixture);
        var user = await harness.SeedAsync();
        var session = await harness.LoginAsync();
        var observer = new MaterialCatalogCommandObserver();
        var observedFactory = new MaterialCatalogContextFactory(fixture, observer);
        using var factory = new MaterialCatalogApiFactory(harness, contextFactory: observedFactory);
        using var client = factory.Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Secret);

        await using var identityWriter = fixture.CreateContext();
        await using var transaction = await identityWriter.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        _ = await identityWriter.Database.SqlQuery<Guid>($"""
            SELECT organization_id AS "Value"
            FROM organizations
            WHERE organization_id = {user.OrganizationId!.Value}
            FOR SHARE
            """).ToListAsync();
        _ = await identityWriter.Database.SqlQuery<Guid>($"""
            SELECT user_id AS "Value"
            FROM users
            WHERE user_id = {user.Id}
            FOR UPDATE
            """).ToListAsync();
        var tracked = await identityWriter.Users
            .Include(candidate => candidate.Roles)
            .ThenInclude(assignment => assignment.Role)
            .SingleAsync(candidate => candidate.Id == user.Id);
        tracked.RemoveRole(tracked.Roles.Single(assignment =>
            assignment.Role.Code == RoleCodes.ProcurementOfficer).RoleId);

        var create = client.PostAsJsonAsync("/api/v1/material-categories", new { name = "Must not commit" });
        await observer.UserAuthorizationLockAttempted.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(create.IsCompleted);

        await identityWriter.SaveChangesAsync();
        await transaction.CommitAsync();

        await AssertProblemAsync(await create, HttpStatusCode.Forbidden,
            MaterialCatalogErrorCodes.AccessDenied);
        await using var verification = fixture.CreateContext();
        Assert.Empty(await verification.MaterialCategories.AsNoTracking().ToListAsync());
    }

    [PostgresFact]
    public async Task Patch_waiting_on_concurrent_role_revocation_is_denied_without_a_write()
    {
        var harness = new AuthenticationHarness(fixture);
        var user = await harness.SeedAsync();
        var category = MaterialCategory.Create("Protected");
        uint categoryXmin;
        await using (var setup = fixture.CreateContext())
        {
            setup.MaterialCategories.Add(category);
            await setup.SaveChangesAsync();
            categoryXmin = setup.Entry(category).Property<uint>("xmin").CurrentValue;
        }
        var session = await harness.LoginAsync();
        var observer = new MaterialCatalogCommandObserver();
        using var factory = new MaterialCatalogApiFactory(harness,
            contextFactory: new MaterialCatalogContextFactory(fixture, observer));
        using var client = factory.Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Secret);
        var categoryEtag = new EntityTagHeaderValue($"\"{MaterialCatalogRevision.ForCategory(new(category.Id, category.Name), categoryXmin)}\"");

        await using var identityWriter = fixture.CreateContext();
        await using var transaction = await identityWriter.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        _ = await identityWriter.Database.SqlQuery<Guid>($"""
            SELECT organization_id AS "Value" FROM organizations
            WHERE organization_id = {user.OrganizationId!.Value} FOR SHARE
            """).ToListAsync();
        _ = await identityWriter.Database.SqlQuery<Guid>($"""
            SELECT user_id AS "Value" FROM users WHERE user_id = {user.Id} FOR UPDATE
            """).ToListAsync();
        var tracked = await identityWriter.Users.Include(candidate => candidate.Roles)
            .ThenInclude(assignment => assignment.Role).SingleAsync(candidate => candidate.Id == user.Id);
        tracked.RemoveRole(tracked.Roles.Single(assignment =>
            assignment.Role.Code == RoleCodes.ProcurementOfficer).RoleId);

        var patch = client.SendAsync(Patch($"/api/v1/material-categories/{category.Id}", categoryEtag,
            new { name = "Must not commit" }));
        await observer.UserAuthorizationLockAttempted.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(patch.IsCompleted);
        await identityWriter.SaveChangesAsync();
        await transaction.CommitAsync();
        await AssertProblemAsync(await patch, HttpStatusCode.Forbidden, MaterialCatalogErrorCodes.AccessDenied);
        await using var verification = fixture.CreateContext();
        Assert.Equal("Protected", await verification.MaterialCategories.Where(x => x.Id == category.Id)
            .Select(x => x.Name).SingleAsync());
    }

    [PostgresFact]
    public async Task Catalog_outage_returns_sanitized_503_without_storage_details()
    {
        var harness = new AuthenticationHarness(fixture);
        await harness.SeedAsync();
        using var factory = new MaterialCatalogApiFactory(harness, unavailableCatalog: true);
        using var client = factory.Client();
        await UseBearerAsync(client, harness);

        var response = await client.GetAsync("/api/v1/material-categories");
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, MaterialCatalogErrorCodes.Unavailable);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Npgsql", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("connection", body, StringComparison.OrdinalIgnoreCase);
    }

    [PostgresFact]
    public async Task Openapi_publishes_only_the_approved_material_catalog_operations()
    {
        var harness = new AuthenticationHarness(fixture);
        using var factory = new MaterialCatalogApiFactory(harness, environment: "Development");
        using var client = factory.Client();

        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = document.GetProperty("paths");
        var catalogPaths = paths.EnumerateObject()
            .Where(path => path.Name.StartsWith("/api/v1/materials", StringComparison.Ordinal)
                || path.Name.StartsWith("/api/v1/material-categories", StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(4, catalogPaths.Length);

        var categories = paths.GetProperty("/api/v1/material-categories");
        AssertResponses(categories.GetProperty("get"), "200", "400", "401", "403", "503");
        AssertResponses(categories.GetProperty("post"), "201", "400", "401", "403", "409", "413", "415",
            "422", "503");
        var materials = paths.GetProperty("/api/v1/materials");
        AssertResponses(materials.GetProperty("get"), "200", "400", "401", "403", "503");
        AssertResponses(materials.GetProperty("post"), "201", "400", "401", "403", "409", "413", "415",
            "422", "503");
        AssertResponses(paths.GetProperty("/api/v1/materials/{materialId}").GetProperty("get"),
            "200", "400", "401", "403", "404", "503");
        AssertResponses(paths.GetProperty("/api/v1/material-categories/{categoryId}").GetProperty("get"),
            "200", "400", "401", "403", "404", "503");
        AssertResponses(paths.GetProperty("/api/v1/material-categories/{categoryId}").GetProperty("patch"),
            "200", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503");
        AssertResponses(paths.GetProperty("/api/v1/materials/{materialId}").GetProperty("patch"),
            "200", "400", "401", "403", "404", "409", "412", "413", "415", "422", "428", "503");
        Assert.Equal(8, catalogPaths.Sum(path => path.Value.EnumerateObject().Count(operation =>
            operation.Name is "get" or "post" or "patch" or "delete")));
        Assert.DoesNotContain(catalogPaths, path => path.Value.TryGetProperty("delete", out _));

        var schemes = document.GetProperty("components").GetProperty("securitySchemes");
        AssertSecurityScheme(schemes.GetProperty("WebCookie"), "apiKey", "cookie", "__Host-buildpro-session");
        AssertSecurityScheme(schemes.GetProperty("MobileBearer"), "http", null, null, "bearer");
        AssertSecurityScheme(schemes.GetProperty("CsrfToken"), "apiKey", "header", "X-CSRF-TOKEN");

        AssertSecurityAlternatives(categories.GetProperty("get"), csrfRequired: false);
        AssertSecurityAlternatives(categories.GetProperty("post"), csrfRequired: true);
        AssertSecurityAlternatives(materials.GetProperty("get"), csrfRequired: false);
        AssertSecurityAlternatives(materials.GetProperty("post"), csrfRequired: true);
        AssertSecurityAlternatives(paths.GetProperty("/api/v1/materials/{materialId}").GetProperty("get"),
            csrfRequired: false);
        AssertSecurityAlternatives(paths.GetProperty("/api/v1/material-categories/{categoryId}").GetProperty("patch"),
            csrfRequired: true);
        AssertSecurityAlternatives(paths.GetProperty("/api/v1/materials/{materialId}").GetProperty("patch"),
            csrfRequired: true);
    }

    private static async Task UseBearerAsync(HttpClient client, AuthenticationHarness harness,
        string email = "auth@example.test")
    {
        var session = await harness.LoginAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Secret);
    }

    private static async Task CsrfAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", response.GetProperty("requestToken").GetString());
    }

    private static object Credentials() => new
    {
        email = "auth@example.test",
        password = AuthenticationHarness.Password
    };

    private static HttpRequestMessage Patch(string path, EntityTagHeaderValue etag, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path) { Content = JsonContent.Create(body) };
        request.Headers.IfMatch.Add(etag);
        return request;
    }

    private static async Task<Guid> CreateCategoryAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/api/v1/material-categories", new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialCategoryId").GetGuid();
    }

    private static async Task<Guid> CreateMaterialAsync(HttpClient client, Guid categoryId, string name,
        string defaultUnit, string? specification)
    {
        var response = await client.PostAsJsonAsync("/api/v1/materials",
            new { materialCategoryId = categoryId, name, defaultUnit, specification });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("materialId").GetGuid();
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status,
        string code, string? field = null)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("requestId").GetString()));
        if (field is not null) Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
    }

    private static void AssertResponses(JsonElement operation, params string[] expected)
    {
        var actual = operation.GetProperty("responses").EnumerateObject()
            .Select(response => response.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(expected.Order(StringComparer.Ordinal), actual);
    }

    private static void AssertSecurityScheme(JsonElement scheme, string type, string? location, string? name,
        string? httpScheme = null)
    {
        Assert.Equal(type, scheme.GetProperty("type").GetString());
        if (location is not null) Assert.Equal(location, scheme.GetProperty("in").GetString());
        if (name is not null) Assert.Equal(name, scheme.GetProperty("name").GetString());
        if (httpScheme is not null) Assert.Equal(httpScheme, scheme.GetProperty("scheme").GetString());
    }

    private static void AssertSecurityAlternatives(JsonElement operation, bool csrfRequired)
    {
        var requirements = operation.GetProperty("security").EnumerateArray().ToArray();
        Assert.Equal(2, requirements.Length);

        var web = Assert.Single(requirements, requirement => requirement.TryGetProperty("WebCookie", out _));
        Assert.Equal(csrfRequired, web.TryGetProperty("CsrfToken", out _));
        Assert.Equal(csrfRequired ? 2 : 1, web.EnumerateObject().Count());

        var mobile = Assert.Single(requirements, requirement => requirement.TryGetProperty("MobileBearer", out _));
        Assert.Single(mobile.EnumerateObject());
    }
}

public sealed class MaterialCatalogApiFactory(
    AuthenticationHarness harness,
    bool unavailableCatalog = false,
    string environment = "Testing",
    IDbContextFactory<BuildProDbContext>? contextFactory = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextFactory<BuildProDbContext>>();
            services.AddSingleton(contextFactory ?? harness.Factory);
            services.RemoveAll<IAuthenticationStore>();
            services.AddScoped<IAuthenticationStore, PostgresAuthenticationStore>();
            services.RemoveAll<ISessionClock>();
            services.AddSingleton<ISessionClock>(harness.Clock);
            services.RemoveAll<SessionPolicy>();
            services.AddSingleton(harness.Policy);
            services.RemoveAll<IMaterialCatalogStore>();
            if (unavailableCatalog)
            {
                services.AddScoped<IMaterialCatalogStore, UnavailableMaterialCatalogStore>();
            }
            else
            {
                services.AddScoped<IMaterialCatalogStore, PostgresMaterialCatalogStore>();
            }
        });
    }

    public HttpClient Client() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        HandleCookies = true,
        AllowAutoRedirect = false
    });
}

public sealed class MaterialCatalogContextFactory(
    PostgresFixture fixture,
    MaterialCatalogCommandObserver observer) : IDbContextFactory<BuildProDbContext>
{
    public BuildProDbContext CreateDbContext() => new(new DbContextOptionsBuilder<BuildProDbContext>()
        .UseNpgsql(fixture.ConnectionString)
        .AddInterceptors(observer)
        .Options);

    public Task<BuildProDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(CreateDbContext());
}

public sealed class MaterialCatalogCommandObserver : DbCommandInterceptor
{
    private readonly TaskCompletionSource _userAuthorizationLockAttempted = new(
        TaskCreationOptions.RunContinuationsAsynchronously);

    public Task UserAuthorizationLockAttempted => _userAuthorizationLockAttempted.Task;
    public int CatalogUpdates { get; private set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.StartsWith("UPDATE material", StringComparison.Ordinal))
            CatalogUpdates++;
        if (command.CommandText.Contains("FROM users", StringComparison.Ordinal)
            && command.CommandText.Contains("FOR SHARE", StringComparison.Ordinal))
        {
            _userAuthorizationLockAttempted.TrySetResult();
        }

        return ValueTask.FromResult(result);
    }
}
