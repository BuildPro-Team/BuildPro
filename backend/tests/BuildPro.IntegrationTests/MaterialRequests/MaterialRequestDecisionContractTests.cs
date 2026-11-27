using System.Net;
using System.Text;
using System.Text.Json;
using BuildPro.Api.MaterialRequests;
using BuildPro.Application.MaterialRequests;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

namespace BuildPro.IntegrationTests.MaterialRequests;

public sealed class MaterialRequestDecisionContractTests(BuildProApiFactory factory) : IClassFixture<BuildProApiFactory>
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private const string Revision = "mr-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    [Theory]
    [InlineData("POST", "approve")]
    [InlineData("POST", "reject")]
    [InlineData("POST", "request-modification")]
    [InlineData("GET", "decisions")]
    public async Task Draft_routes_are_absent_from_the_runtime(string method, string route)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new("https://localhost") });
        using var request = new HttpRequestMessage(new HttpMethod(method),
            $"/api/v1/material-requests/019a2f32-1234-7000-8000-000000000020/{route}");
        using var response = await client.SendAsync(request);

        // The fallback authorization policy challenges even an unregistered path.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>().Select(endpoint => endpoint.RoutePattern.RawText).ToArray();
        Assert.Contains(endpoints, path => path?.StartsWith("api/v1/material-requests/", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(endpoints, path =>
            path?.StartsWith("api/v1/material-requests/", StringComparison.OrdinalIgnoreCase) == true &&
            path.EndsWith("/" + route, StringComparison.OrdinalIgnoreCase));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData("{}", null, false)]
    [InlineData("{\"comments\":null}", null, true)]
    [InlineData("{\"comments\":\"Check 🌍 placement\"}", "Check 🌍 placement", true)]
    public async Task Decision_body_binds_only_the_optional_comment(string body, string? comment, bool present)
    {
        var result = await FilterAsync(Encoding.UTF8.GetBytes(body));
        Assert.Null(result.Problem);
        Assert.NotNull(result.Input);
        Assert.Equal(comment, result.Input.Comments);
        Assert.Equal(present, result.Present.Contains("comments"));
        Assert.Equal(nameof(MaterialRequestDecisionRequest), result.Input.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"comments\":true}")]
    [InlineData("{\"comments\":{}}")]
    [InlineData("{\"Comments\":\"wrong casing\"}")]
    [InlineData("{\"comments\":null,\"comments\":\"duplicate\"}")]
    [InlineData("{\"comments\":null,\"co\\u006dments\":\"duplicate\"}")]
    [InlineData("{\"comments\":\"\\uD800\"}")]
    [InlineData("{\"comments\":\"\\uDC00\"}")]
    [InlineData("{\"comments\":\"\\uD800A\"}")]
    [InlineData("{} {}")]
    [InlineData("{/*comment*/}")]
    [InlineData("{\"\\uD800\":null}")]
    [InlineData("{\"decidedByUserId\":\"synthetic actor\"}")]
    [InlineData("{\"decidedAt\":\"2026-11-23T00:00:00Z\"}")]
    [InlineData("{\"decision\":\"APPROVED\"}")]
    [InlineData("{\"comments\":null,}")]
    public async Task Invalid_decision_json_fails_before_binding(string body)
    {
        var result = await FilterAsync(Encoding.UTF8.GetBytes(body));
        Assert.Null(result.Input);
        AssertProblem(result.Problem, 400, MaterialRequestCodes.InvalidRequest);
    }

    [Fact]
    public async Task Body_limits_and_utf8_are_enforced_with_or_without_content_length()
    {
        var malformed = Encoding.ASCII.GetBytes("{\"comments\":\"")
            .Concat(new byte[] { 0xc3, 0x28 }).Concat(Encoding.ASCII.GetBytes("\"}")).ToArray();
        AssertProblem((await FilterAsync(malformed)).Problem, 400, MaterialRequestCodes.InvalidRequest);
        AssertProblem((await FilterAsync("{}", "text/plain")).Problem, 415, MaterialRequestCodes.UnsupportedMediaType);
        AssertProblem((await FilterAsync("{}", "application/json; charset=utf-16")).Problem, 415, MaterialRequestCodes.UnsupportedMediaType);

        var exactLimit = "{}" + new string(' ', MaterialRequestBodyAttribute.MaximumBytes - 2);
        Assert.NotNull((await FilterAsync(exactLimit)).Input);
        var oversized = exactLimit + " ";
        foreach (var knownLength in new[] { true, false })
            AssertProblem((await FilterAsync(Encoding.UTF8.GetBytes(oversized), knownLength: knownLength)).Problem,
                413, MaterialRequestCodes.PayloadTooLarge);
    }

    [Theory]
    [InlineData("application/problem+json")]
    [InlineData("application/json; charset=utf-8; charset=utf-16")]
    [InlineData("application/json; charset=utf-8; charset=utf-8")]
    public async Task Decision_body_requires_unambiguous_application_json(string mediaType)
    {
        var result = await FilterAsync("{}", mediaType);
        Assert.Null(result.Input);
        AssertProblem(result.Problem, 415, MaterialRequestCodes.UnsupportedMediaType);
    }

    [Fact]
    public async Task Cancelled_body_read_never_reaches_model_binding()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            FilterAsync("{}"u8.ToArray(), cancellation: cancellation.Token));
    }

    [Fact]
    public void Conditional_decisions_require_one_quoted_strong_parent_revision()
    {
        var request = new DefaultHttpContext().Request;
        AssertProblem(MaterialRequestHttp.IfMatch(request).Error, 428, MaterialRequestCodes.PreconditionRequired);
        var tag = $"\"{Revision}\"";
        request.Headers.IfMatch = tag;
        Assert.Equal((Revision, null), MaterialRequestHttp.IfMatch(request));
        foreach (var value in new[] { "", " " + tag, tag + " ", tag + "\r\n", Revision, "W/" + tag, "*", tag + ", " + tag, "\"other.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"" })
        {
            request.Headers.IfMatch = value;
            AssertProblem(MaterialRequestHttp.IfMatch(request).Error, 400, MaterialRequestCodes.InvalidRequest);
        }
        request.Headers.IfMatch = new StringValues([tag, tag]);
        AssertProblem(MaterialRequestHttp.IfMatch(request).Error, 400, MaterialRequestCodes.InvalidRequest);
    }

    [Theory]
    [InlineData(MaterialRequestDecisionKind.Approved, "APPROVED", null)]
    [InlineData(MaterialRequestDecisionKind.Rejected, "REJECTED", "Wrong grade")]
    [InlineData(MaterialRequestDecisionKind.ModificationRequested, "MODIFICATION_REQUESTED", "Check quantity")]
    public void History_serializes_exactly_the_proposed_wire_fields_and_preserves_nulls(
        MaterialRequestDecisionKind kind, string status, string? reason)
    {
        var request = MaterialRequest.Create(Guid.NewGuid(), Guid.NewGuid(), null, TimeProvider.System);
        request.AddItem(Material.Create(Guid.NewGuid(), "Fixture material", "each", null),
            RequestedQuantity.FromStored(1m), null);
        request.Submit();
        var decision = request.RecordDecision(kind, Guid.NewGuid(), reason, TimeProvider.System);
        var dto = MaterialRequestDecisionPageResponse.From(new([decision], new(2, 1, 2, 2)));
        Assert.Equal(nameof(MaterialRequestDecisionResponse), Assert.Single(dto.Data).ToString());
        var payload = JsonSerializer.SerializeToElement(dto, WebJson);
        var row = payload.GetProperty("data")[0];

        Assert.Equal(new[] { "comments", "decidedAt", "decidedByUserId", "decision", "materialRequestDecisionId", "materialRequestId" },
            row.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.Equal(decision.Id, row.GetProperty("materialRequestDecisionId").GetGuid());
        Assert.Equal(request.Id, row.GetProperty("materialRequestId").GetGuid());
        Assert.Equal(decision.DecidedByUserId, row.GetProperty("decidedByUserId").GetGuid());
        Assert.Equal(status, row.GetProperty("decision").GetString());
        Assert.Equal(reason, row.GetProperty("comments").GetString());
        Assert.Equal(decision.DecidedAt, row.GetProperty("decidedAt").GetDateTime());
        Assert.EndsWith("Z", row.GetProperty("decidedAt").GetString(), StringComparison.Ordinal);
        Assert.Equal(2, payload.GetProperty("page").GetProperty("number").GetInt32());
    }

    [Theory]
    [InlineData(MaterialRequestErrorKind.Forbidden, 403, MaterialRequestCodes.AccessDenied)]
    [InlineData(MaterialRequestErrorKind.NotFound, 404, MaterialRequestCodes.NotFound)]
    [InlineData(MaterialRequestErrorKind.InvalidTransition, 409, MaterialRequestCodes.InvalidTransition)]
    [InlineData(MaterialRequestErrorKind.StaleRevision, 412, MaterialRequestCodes.VersionConflict)]
    [InlineData(MaterialRequestErrorKind.Validation, 422, MaterialRequestCodes.ValidationFailed)]
    [InlineData(MaterialRequestErrorKind.Unavailable, 503, MaterialRequestCodes.Unavailable)]
    public void Decision_failures_use_sanitized_problem_details(MaterialRequestErrorKind kind, int status, string code)
    {
        var context = new DefaultHttpContext { TraceIdentifier = "fixture-request" };
        context.Request.Headers.IfMatch = "synthetic-private-input";
        var error = MaterialRequestHttp.Error(context, new(kind, kind == MaterialRequestErrorKind.Validation ? "comments" : null));
        var payload = AssertProblem(error, status, code);
        Assert.Equal("fixture-request", payload.GetProperty("requestId").GetString());
        Assert.False(payload.TryGetProperty("detail", out _));
        Assert.DoesNotContain("synthetic-private-input", payload.GetRawText());
        if (kind == MaterialRequestErrorKind.Validation)
            Assert.Equal("The supplied value is invalid.", payload.GetProperty("errors").GetProperty("comments")[0].GetString());
        else
            Assert.False(payload.TryGetProperty("errors", out _));
    }

    private static Task<BodyResult> FilterAsync(string body, string mediaType = "application/json") =>
        FilterAsync(Encoding.UTF8.GetBytes(body), mediaType);

    private static async Task<BodyResult> FilterAsync(byte[] body, string mediaType = "application/json", bool knownLength = true,
        CancellationToken cancellation = default)
    {
        var http = new DefaultHttpContext { RequestAborted = cancellation };
        http.Request.ContentType = mediaType;
        http.Request.ContentLength = knownLength ? body.Length : null;
        using var stream = new MemoryStream(body);
        http.Request.Body = stream;
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var context = new ResourceExecutingContext(action, [], []);
        MaterialRequestDecisionRequest? input = null;
        await new MaterialRequestDecisionBodyAttribute().OnResourceExecutionAsync(context, async () =>
        {
            input = await JsonSerializer.DeserializeAsync<MaterialRequestDecisionRequest>(http.Request.Body, WebJson);
            return new ResourceExecutedContext(action, []);
        });
        return new(input, context.Result as ObjectResult, MaterialRequestBodyAttribute.Present(http));
    }

    private static JsonElement AssertProblem(ObjectResult? result, int status, string code)
    {
        Assert.NotNull(result);
        Assert.Equal(status, result.StatusCode);
        Assert.Equal("application/problem+json", Assert.Single(result.ContentTypes));
        var payload = JsonSerializer.SerializeToElement(Assert.IsType<ProblemDetails>(result.Value), WebJson);
        Assert.Equal(code, payload.GetProperty("code").GetString());
        return payload;
    }

    private sealed record BodyResult(MaterialRequestDecisionRequest? Input, ObjectResult? Problem, IReadOnlySet<string> Present);
}
