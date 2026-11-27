using System.Net;
using System.Net.Http.Json;
using System.Text;
using BuildPro.Domain.Identity;
using BuildPro.IntegrationTests.Authentication;
using BuildPro.IntegrationTests.Identity;
using BuildPro.IntegrationTests.Materials;

namespace BuildPro.IntegrationTests.Suppliers;

public sealed partial class SupplierCatalogApiTests
{
    private const string HttpProbe = "echo-probe";

    [PostgresTheory]
    [InlineData("application/json", null, false)]
    [InlineData("application/json; charset=utf-8", null, false)]
    [InlineData("APPLICATION/JSON; ChArSeT=UtF-8", null, false)]
    [InlineData("application/json; charset=\"UTF-8\"", null, false)]
    [InlineData("application/json; charset=\"ut\\f-8\"", null, false)]
    [InlineData("application/json; charset=iso-8859-1", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/json; charset=utf-8; CHARSET=utf-8", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/json; charset=utf-8; Charset=\"iso-8859-1\"", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/json; Charset=\"iso-8859-1\"; charset=utf-8", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/json; charset=\"echo-probe", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/json; charset", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/json; charset=", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/json; charset =utf-8", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/json; charset= utf-8", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application / json", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/problem+json", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/vnd.buildpro+json", HttpStatusCode.UnsupportedMediaType, false)]
    [InlineData("application/json", HttpStatusCode.BadRequest, true)]
    public async Task Supplier_write_routes_validate_raw_content_type(string contentType, HttpStatusCode? rejection, bool invalidUtf8)
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var (material, _) = await MaterialsAsync();
        using var factory = new MaterialCatalogApiFactory(_auth);
        using var client = await ClientAsync(factory, owner);
        using var rawClient = new HttpClient(factory.Server.CreateHandler(context => context.Request.Headers.ContentType = contentType))
        {
            BaseAddress = client.BaseAddress
        };
        rawClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        using var create = await WriteAsync(HttpMethod.Post, Profile, """{"companyName":"Café echo-probe"}""", HttpStatusCode.Created);
        using var profile = rejection is not null ? await CreateProfileAsync(client) : null;
        var createdProfile = profile ?? create;
        if (rejection is null)
            Assert.Equal("Café echo-probe", (await BodyAsync(create)).GetProperty("companyName").GetString());

        const string renamed = """{"companyName":"Renamed echo-probe"}""";
        using var rename = await WriteAsync(HttpMethod.Patch, Profile, renamed, HttpStatusCode.OK, Tag(createdProfile));
        var currentProfile = rejection is null ? rename : createdProfile;

        using var createListing = await WriteAsync(HttpMethod.Post, Listings,
            $$"""{"materialId":"{{material.Id:D}}","productDescription":"Pièce echo-probe"}""", HttpStatusCode.Created);
        using var listing = rejection is not null ? await client.PostAsJsonAsync(Listings, new { materialId = material.Id }) : null;
        if (listing is not null) Assert.Equal(HttpStatusCode.Created, listing.StatusCode);
        var createdListing = listing ?? createListing;
        using var editListing = await WriteAsync(HttpMethod.Patch, createdListing.Headers.Location!.OriginalString,
            """{"productDescription":"Edited echo-probe"}""", HttpStatusCode.OK, Tag(createdListing));

        using var deactivate = await WriteAsync(HttpMethod.Post, Profile + "/deactivate", LifecycleBody(currentProfile), HttpStatusCode.OK);
        using var inactive = rejection is not null ? await client.PostAsJsonAsync(Profile + "/deactivate",
            new { expectedSupplierRevision = Token(currentProfile) }) : null;
        var deactivated = inactive ?? deactivate;
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.Equal("INACTIVE", (await BodyAsync(deactivated)).GetProperty("status").GetString());

        using var activate = await WriteAsync(HttpMethod.Post, Profile + "/activate", LifecycleBody(deactivated), HttpStatusCode.OK);
        if (rejection is null)
            Assert.Equal("ACTIVE", (await BodyAsync(activate)).GetProperty("status").GetString());

        static string LifecycleBody(HttpResponseMessage response) => $$"""{"expectedSupplierRevision":"{{Token(response)}}"}""";

        async Task<HttpResponseMessage> WriteAsync(HttpMethod method, string path, string json, HttpStatusCode success, string? tag = null)
        {
            var before = rejection is not null ? await CatalogSnapshotAsync() : null;
            var bytes = Encoding.UTF8.GetBytes(json);
            if (invalidUtf8) bytes = [..bytes.AsSpan(0, bytes.Length - 2), 0xc3, 0x28, ..bytes.AsSpan(bytes.Length - 2)];
            var response = await SendRawSupplierBodyAsync(rawClient, method, path, contentType, bytes, tag);
            if (rejection is { } status)
            {
                var code = status == HttpStatusCode.UnsupportedMediaType ? "SUPPLIER_UNSUPPORTED_MEDIA_TYPE" : "SUPPLIER_INVALID_REQUEST";
                await AssertSanitizedSupplierHttpErrorAsync(response, status, code);
                Assert.Equal(before, await CatalogSnapshotAsync());
            }
            else
            {
                Assert.Equal(success, response.StatusCode);
            }
            return response;
        }
    }

    [PostgresFact]
    public async Task Supplier_content_type_is_checked_after_auth_csrf_eligibility_and_size_but_before_json()
    {
        var owner = await UserAsync(OrganizationType.Supplier, RoleCodes.Supplier);
        var buyer = await UserAsync(OrganizationType.ConstructionCompany, RoleCodes.ProcurementOfficer);
        using var factory = new MaterialCatalogApiFactory(_auth);
        using var anonymous = factory.Client();
        using var buyerClient = await ClientAsync(factory, buyer);
        using var ownerClient = await ClientAsync(factory, owner);
        using var web = factory.Client();
        await SetCsrfAsync(web);
        using var login = await web.PostAsJsonAsync("/api/v1/auth/login",
            new { email = owner.Email, password = AuthenticationHarness.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        web.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");

        const string badMedia = "application/json; charset=\"echo-probe";
        const string json = "application/json";
        var invalidJson = "echo-probe"u8.ToArray();
        var oversized = new byte[(16 * 1024) + 1];
        var before = await CatalogSnapshotAsync();

        await RejectAsync(anonymous, badMedia, oversized, HttpStatusCode.Unauthorized, "AUTH_REQUIRED");
        await RejectAsync(web, badMedia, oversized, HttpStatusCode.BadRequest, "AUTH_CSRF_INVALID");
        await RejectAsync(buyerClient, badMedia, oversized, HttpStatusCode.Forbidden, "ACCESS_DENIED");
        await RejectAsync(ownerClient, badMedia, oversized, HttpStatusCode.RequestEntityTooLarge, "SUPPLIER_PAYLOAD_TOO_LARGE");
        await RejectAsync(ownerClient, badMedia, invalidJson, HttpStatusCode.UnsupportedMediaType, "SUPPLIER_UNSUPPORTED_MEDIA_TYPE");
        await RejectAsync(ownerClient, json, invalidJson, HttpStatusCode.BadRequest, "SUPPLIER_INVALID_REQUEST");
        await RejectAsync(ownerClient, json, "[]"u8.ToArray(), HttpStatusCode.BadRequest, "SUPPLIER_INVALID_REQUEST");
        await RejectAsync(ownerClient, json, "{}"u8.ToArray(), HttpStatusCode.UnprocessableEntity, "SUPPLIER_VALIDATION_FAILED");

        async Task RejectAsync(HttpClient client, string contentType, byte[] bytes, HttpStatusCode status, string code)
        {
            using var response = await SendRawSupplierBodyAsync(client, HttpMethod.Post, Profile, contentType, bytes);
            await AssertSanitizedSupplierHttpErrorAsync(response, status, code);
            Assert.Equal(before, await CatalogSnapshotAsync());
        }
    }

    private static async Task<HttpResponseMessage> SendRawSupplierBodyAsync(HttpClient client, HttpMethod method,
        string path, string contentType, byte[] bytes, string? tag = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = new ByteArrayContent(bytes) };
        Assert.True(request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType));
        if (tag is not null) request.Headers.Add("If-Match", tag);
        return await client.SendAsync(request);
    }

    private static async Task AssertSanitizedSupplierHttpErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        await ErrorAsync(response, status, code);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await BodyAsync(response);
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("requestId").GetString()));
        Assert.False(problem.TryGetProperty("detail", out _));
        Assert.DoesNotContain(HttpProbe, problem.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }
}
