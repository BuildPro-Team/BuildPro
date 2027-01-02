using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using BuildPro.Api.Authentication;
using BuildPro.Application.Admin;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

/// <summary>
/// Platform administration. Requires an authenticated session holding SYSTEM_ADMINISTRATOR; the query and command layers
/// additionally re-verify an active, organization-less administrator inside their own transaction. Business roles never
/// grant access, and the administrator role grants no business-record access elsewhere. Mutations change only
/// organization-bound business accounts and organizations, require If-Match revisions for existing records and are
/// protected by the session CSRF middleware for browser sessions. Audit events carry identifiers and outcomes only.
/// </summary>
[ApiController, Authorize(Roles = RoleCodes.SystemAdministrator), Route("api/v1/admin")]
public sealed class AdminController(IAdminQueries queries, IAdminCommands commands, IHostEnvironment environment,
    ILogger<AdminController> logger) : ControllerBase
{
    private const int MaxBodyBytes = 4096;
    private static readonly string[] UserKeys = ["page", "pageSize", "search", "organizationId", "role", "status"];
    private static readonly string[] OrganizationKeys = ["page", "pageSize", "search", "type", "status"];

    [HttpGet("dashboard"), SessionActivity, ProducesResponseType<AdminDashboard>(200)]
    public Task<IActionResult> Dashboard(CancellationToken ct) => Request.Query.Count != 0
        ? Task.FromResult(Invalid()) : Answer(() => queries.DashboardAsync(Actor(), ct));

    [HttpGet("users"), SessionActivity, ProducesResponseType<AdminUserPage>(200)]
    public Task<IActionResult> Users(CancellationToken ct)
    {
        if (!Paging(UserKeys, out var page, out var size, out var search)) return Task.FromResult(Invalid());
        var organization = Single("organizationId"); var role = Single("role"); var status = Single("status");
        Guid? organizationId = null; var platform = organization == "PLATFORM";
        if (organization is not null && !platform)
        {
            if (!Guid.TryParse(organization, out var parsed)) return Task.FromResult(Invalid());
            organizationId = parsed;
        }
        if (role is not null && !AdminCodes.Roles.Contains(role) || status is not null && !AdminCodes.AccountStatuses.Contains(status))
            return Task.FromResult(Invalid());
        return Answer(() => queries.UsersAsync(Actor(), new AdminUserQuery(page, size, search, organizationId, platform, role, status), ct));
    }

    [HttpGet("users/{userId:guid}"), SessionActivity, ProducesResponseType<AdminUser>(200)]
    public Task<IActionResult> UserDetail(Guid userId, CancellationToken ct) => Request.Query.Count != 0
        ? Task.FromResult(Invalid()) : Lookup(() => queries.UserAsync(Actor(), userId, ct), "ADMIN_USER_NOT_FOUND", "This account does not exist.");

    [HttpGet("organizations"), SessionActivity, ProducesResponseType<AdminOrganizationPage>(200)]
    public Task<IActionResult> Organizations(CancellationToken ct)
    {
        if (!Paging(OrganizationKeys, out var page, out var size, out var search)) return Task.FromResult(Invalid());
        var type = Single("type"); var status = Single("status");
        if (type is not null && !AdminCodes.OrganizationTypes.Contains(type) || status is not null && !AdminCodes.OrganizationStatuses.Contains(status))
            return Task.FromResult(Invalid());
        return Answer(() => queries.OrganizationsAsync(Actor(), new AdminOrganizationQuery(page, size, search, type, status), ct));
    }

    [HttpGet("organizations/{organizationId:guid}"), SessionActivity, ProducesResponseType<AdminOrganizationDetail>(200)]
    public Task<IActionResult> OrganizationDetail(Guid organizationId, CancellationToken ct) => Request.Query.Count != 0
        ? Task.FromResult(Invalid()) : Lookup(() => queries.OrganizationAsync(Actor(), organizationId, ct), "ADMIN_ORGANIZATION_NOT_FOUND", "This organization does not exist.");

    /// <summary>Sanitized system status. Telemetry BuildPro does not collect (CPU, memory, uptime) is never reported.</summary>
    [HttpGet("system"), SessionActivity, ProducesResponseType<AdminSystemResponse>(200)]
    public async Task<IActionResult> SystemStatus(CancellationToken ct)
    {
        if (Request.Query.Count != 0) return Invalid();
        try
        {
            var status = await queries.SystemAsync(Actor(), ct);
            if (status is null) return Denied();
            return Ok(new AdminSystemResponse("AVAILABLE", ApplicationVersion(), environment.EnvironmentName, status.DatabaseStatus,
                status.DatabaseMajorVersion, status.SchemaVersion, status.PendingMigrations, "SERVER_LOG_ONLY", status.CheckedAt));
        }
        catch (AdminUnavailableException) { return Unavailable(); }
    }

    /// <summary>
    /// Creates an active business account with an administrator-entered initial password (approved policy). The password is
    /// validated, hashed by the existing service and never echoed, logged or returned.
    /// </summary>
    [HttpPost("users"), SessionActivity, ProducesResponseType<AdminUser>(201)]
    public async Task<IActionResult> CreateUser(CancellationToken ct)
    {
        if (Request.Query.Count != 0) return Invalid();
        var (body, error) = await ReadBody(["fullName", "email", "organizationId", "roles", "password"], ct);
        if (error is not null) return error;
        foreach (var field in new[] { "fullName", "email", "organizationId", "password" })
            if (body.GetProperty(field).ValueKind != JsonValueKind.String) return Validation(field);
        if (!Guid.TryParseExact(body.GetProperty("organizationId").GetString(), "D", out var organizationId)) return Validation("organizationId");
        if (body.GetProperty("roles") is not { ValueKind: JsonValueKind.Array } array || array.GetArrayLength() > AdminCodes.Roles.Length
            || array.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
            return Validation("roles");
        var input = new AdminUserCreate(body.GetProperty("fullName").GetString()!, body.GetProperty("email").GetString()!, organizationId,
            array.EnumerateArray().Select(item => item.GetString()!).ToList(), body.GetProperty("password").GetString()!);
        var result = await Mutation("user.create", null, () => commands.CreateUserAsync(Actor(), input, ct), "ADMIN_USER_NOT_FOUND");
        if (result is OkObjectResult { Value: AdminUser created })
            return Created($"/api/v1/admin/users/{created.UserId}", created);
        return result;
    }

    [HttpPut("users/{userId:guid}/roles"), SessionActivity, ProducesResponseType<AdminUser>(200)]
    public async Task<IActionResult> SetRoles(Guid userId, CancellationToken ct)
    {
        var (revision, precondition) = IfMatch(AdminRevision.UserPrefix);
        if (precondition is not null) return precondition;
        var (body, error) = await ReadBody(["roles"], ct);
        if (error is not null) return error;
        if (body.GetProperty("roles") is not { ValueKind: JsonValueKind.Array } array || array.GetArrayLength() > AdminCodes.Roles.Length
            || array.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
            return Validation("roles");
        var roles = array.EnumerateArray().Select(item => item.GetString()!).ToList();
        return await Mutation("user.set-roles", userId, () => commands.SetRolesAsync(Actor(), userId, revision!, new AdminRoleChange(roles), ct),
            "ADMIN_USER_NOT_FOUND");
    }

    [HttpPut("users/{userId:guid}/status"), SessionActivity, ProducesResponseType<AdminUser>(200)]
    public async Task<IActionResult> SetUserStatus(Guid userId, CancellationToken ct)
    {
        var (revision, precondition) = IfMatch(AdminRevision.UserPrefix);
        if (precondition is not null) return precondition;
        var (body, error) = await ReadBody(["status"], ct);
        if (error is not null) return error;
        if (body.GetProperty("status") is not { ValueKind: JsonValueKind.String } status) return Validation("status");
        return await Mutation("user.set-status", userId,
            () => commands.SetUserStatusAsync(Actor(), userId, revision!, new AdminStatusChange(status.GetString()!), ct), "ADMIN_USER_NOT_FOUND");
    }

    [HttpPost("organizations"), SessionActivity, ProducesResponseType<AdminOrganization>(201)]
    public async Task<IActionResult> CreateOrganization(CancellationToken ct)
    {
        if (Request.Query.Count != 0) return Invalid();
        var (body, error) = await ReadBody(["name", "type"], ct);
        if (error is not null) return error;
        if (body.GetProperty("name").ValueKind != JsonValueKind.String) return Validation("name");
        if (body.GetProperty("type").ValueKind != JsonValueKind.String) return Validation("type");
        var input = new AdminOrganizationCreate(body.GetProperty("name").GetString()!, body.GetProperty("type").GetString()!);
        var result = await Mutation("organization.create", null, () => commands.CreateOrganizationAsync(Actor(), input, ct), "ADMIN_ORGANIZATION_NOT_FOUND");
        if (result is OkObjectResult { Value: AdminOrganization created })
            return Created($"/api/v1/admin/organizations/{created.OrganizationId}", created);
        return result;
    }

    [HttpPut("organizations/{organizationId:guid}/status"), SessionActivity, ProducesResponseType<AdminOrganization>(200)]
    public async Task<IActionResult> SetOrganizationStatus(Guid organizationId, CancellationToken ct)
    {
        var (revision, precondition) = IfMatch(AdminRevision.OrganizationPrefix);
        if (precondition is not null) return precondition;
        var (body, error) = await ReadBody(["status"], ct);
        if (error is not null) return error;
        if (body.GetProperty("status") is not { ValueKind: JsonValueKind.String } status) return Validation("status");
        return await Mutation("organization.set-status", organizationId,
            () => commands.SetOrganizationStatusAsync(Actor(), organizationId, revision!, new AdminStatusChange(status.GetString()!), ct),
            "ADMIN_ORGANIZATION_NOT_FOUND");
    }

    private AdminActor Actor() => new(
        Guid.TryParse(HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var user) ? user : Guid.Empty,
        Guid.TryParse(HttpContext.User.FindFirstValue("organization_id"), out var organization) ? organization : null);

    private string? Single(string key) => Request.Query.TryGetValue(key, out var values) ? values.ToString() : null;

    private bool Paging(string[] allowed, out int page, out int size, out string? search)
    {
        page = 1; size = 25; search = null;
        foreach (var (key, values) in Request.Query)
            if (!allowed.Contains(key, StringComparer.Ordinal) || values.Count != 1 || string.IsNullOrEmpty(values[0])) return false;
        if (Single("page") is { } pageText && (!int.TryParse(pageText, out page) || page < 1 || page > 100_000)) return false;
        if (Single("pageSize") is { } sizeText && (!int.TryParse(sizeText, out size) || size < 1 || size > AdminLimits.MaxPageSize)) return false;
        if (Single("search") is { } text)
        {
            search = text.Trim();
            if (search.Length > AdminLimits.MaxSearchLength || search.Any(char.IsControl)) return false;
            if (search.Length == 0) search = null;
        }
        return true;
    }

    private async Task<IActionResult> Answer<T>(Func<Task<T?>> read) where T : class
    {
        try
        {
            var result = await read();
            return result is null ? Denied() : Ok(result);
        }
        catch (AdminUnavailableException) { return Unavailable(); }
    }

    private async Task<IActionResult> Lookup<T>(Func<Task<AdminLookup<T>?>> read, string notFoundCode, string notFoundTitle) where T : class
    {
        try
        {
            var result = await read();
            if (result is null) return Denied();
            if (result.NotFound) return Failure(404, notFoundCode, notFoundTitle);
            if (result.Revision is { } revision) Response.Headers.ETag = $"\"{revision}\"";
            return Ok(result.Value);
        }
        catch (AdminUnavailableException) { return Unavailable(); }
    }

    /// <summary>Runs one command, maps its outcome and writes a sanitized audit event (identifiers and outcome only).</summary>
    private async Task<IActionResult> Mutation<T>(string action, Guid? target, Func<Task<AdminCommandResult<T>>> run, string notFoundCode)
        where T : class
    {
        var actor = Actor();
        AdminCommandResult<T> result;
        try { result = await run(); }
        catch (AdminUnavailableException)
        {
            logger.LogWarning("Admin audit {Action} outcome {Outcome} actor {ActorId} target {TargetId} request {RequestId}",
                action, "UNAVAILABLE", actor.UserId, target, HttpContext.TraceIdentifier);
            return Unavailable();
        }
        logger.LogInformation("Admin audit {Action} outcome {Outcome} actor {ActorId} target {TargetId} request {RequestId}",
            action, result.Status, actor.UserId, target ?? (result.Value as AdminOrganization)?.OrganizationId ?? (result.Value as AdminUser)?.UserId,
            HttpContext.TraceIdentifier);
        if (result.IsSuccess)
        {
            Response.Headers.ETag = $"\"{result.Revision}\"";
            return Ok(result.Value);
        }
        return result.Status switch
        {
            AdminCommandStatus.Forbidden => Denied(),
            AdminCommandStatus.NotFound => Failure(404, notFoundCode, "The record does not exist."),
            AdminCommandStatus.Invalid => Validation(result.Field),
            AdminCommandStatus.StaleRevision => Failure(412, "ADMIN_VERSION_CONFLICT", "The record changed. Refresh it before trying again."),
            AdminCommandStatus.PlatformAccountProtected => Failure(409, "ADMIN_PLATFORM_ACCOUNT_PROTECTED",
                "Platform administrator accounts cannot be changed through the administration API."),
            AdminCommandStatus.NoChange => Failure(409, "ADMIN_NO_CHANGE", "The record already has this value; nothing was changed."),
            AdminCommandStatus.AccountNotActive => Failure(409, "ADMIN_ACCOUNT_NOT_ACTIVE", "Only active accounts can have their roles changed."),
            AdminCommandStatus.RoleNotEligible => Failure(422, "ADMIN_ROLE_NOT_ELIGIBLE", "These roles are not eligible for the account's organization type.", result.Field),
            AdminCommandStatus.OrganizationInactive => Failure(409, "ADMIN_ORGANIZATION_INACTIVE", "The organization is inactive."),
            AdminCommandStatus.DuplicateOrganizationName => Failure(409, "ADMIN_DUPLICATE_ORGANIZATION_NAME", "An organization with this name already exists.", result.Field),
            AdminCommandStatus.RoleCatalogIncomplete => Failure(409, "ADMIN_ROLE_CATALOG_INCOMPLETE", "The role catalog lacks a requested role."),
            AdminCommandStatus.DuplicateEmail => Failure(409, "ADMIN_DUPLICATE_EMAIL", "An account with this email address already exists.", result.Field),
            AdminCommandStatus.PasswordRejected => PasswordRejected(result.Reason),
            _ => Unavailable()
        };
    }

    private (string? Revision, IActionResult? Error) IfMatch(string prefix)
    {
        if (Request.Query.Count != 0) return (null, Invalid());
        if (!Request.Headers.TryGetValue("If-Match", out var values))
            return (null, Failure(428, "ADMIN_PRECONDITION_REQUIRED", "A current record revision (If-Match) is required."));
        var raw = values.Count == 1 ? values[0] : null;
        if (raw is { Length: > 2 and < 128 } && raw[0] == '"' && raw[^1] == '"' && AdminRevision.IsWellFormed(raw[1..^1], prefix))
            return (raw[1..^1], null);
        return (null, Failure(400, "ADMIN_INVALID_REQUEST", "The If-Match revision is malformed."));
    }

    /// <summary>Reads a small JSON object that must contain exactly the expected members (no overposting, no duplicates).</summary>
    private async Task<(JsonElement Body, IActionResult? Error)> ReadBody(string[] members, CancellationToken ct)
    {
        if (Request.ContentType is not { } type || !type.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase))
            return (default, Failure(415, "ADMIN_UNSUPPORTED_MEDIA_TYPE", "Send the request body as application/json."));
        if (Request.ContentLength > MaxBodyBytes) return (default, Failure(413, "ADMIN_BODY_TOO_LARGE", "The request body is too large."));
        using var buffer = new MemoryStream(MaxBodyBytes);
        var chunk = new byte[MaxBodyBytes];
        try
        {
            int read;
            while ((read = await Request.Body.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > MaxBodyBytes) return (default, Failure(413, "ADMIN_BODY_TOO_LARGE", "The request body is too large."));
                buffer.Write(chunk, 0, read);
            }
            var bytes = buffer.GetBuffer().AsMemory(0, (int)buffer.Length);
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (default, Invalid());
            var names = root.EnumerateObject().Select(property => property.Name).ToList();
            if (names.Count != members.Length || names.Distinct(StringComparer.Ordinal).Count() != names.Count
                || names.Any(name => !members.Contains(name, StringComparer.Ordinal)))
                return (default, Invalid());
            ValidateJsonText(bytes.Span, chunk);
            return (root.Clone(), null);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException) { return (default, Invalid()); }
        finally
        {
            Array.Clear(buffer.GetBuffer());
            Array.Clear(chunk);
        }
    }

    private static void ValidateJsonText(ReadOnlySpan<byte> body, Span<byte> scratch)
    {
        // JsonDocument decodes strings lazily. Validate them before passing the body to a command.
        var reader = new Utf8JsonReader(body, new JsonReaderOptions { MaxDepth = 4 });
        while (reader.Read())
            if (reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName)
                reader.CopyString(scratch);
    }

    private static string ApplicationVersion() =>
        typeof(AdminController).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(AdminController).Assembly.GetName().Version?.ToString() ?? "unknown";

    private IActionResult PasswordRejected(string? reason)
    {
        var problem = Failure(422, "ADMIN_PASSWORD_REJECTED", "The initial password does not meet the credential policy.", "password");
        ((ProblemDetails)problem.Value!).Extensions["reason"] = reason; // A fixed policy code; the password is never echoed.
        return problem;
    }

    private IActionResult Invalid() => Failure(400, "ADMIN_INVALID_REQUEST", "Check the administration request.");
    private IActionResult Validation(string? field) => Failure(422, "ADMIN_VALIDATION_FAILED", "Check the highlighted value.", field);
    private IActionResult Denied() => Failure(403, "ACCESS_DENIED", "Platform administration is unavailable to your account.");
    private IActionResult Unavailable() => Failure(503, "ADMIN_UNAVAILABLE", "Administration data is temporarily unavailable.");

    private ObjectResult Failure(int status, string code, string title, string? field = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Extensions = { ["code"] = code, ["requestId"] = HttpContext.TraceIdentifier }
        };
        if (field is not null) problem.Extensions["errors"] = new Dictionary<string, string[]> { [field] = ["The supplied value is invalid."] };
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}

/// <summary>Sanitized platform status: no connection details, configuration, secrets, logs or tenant data.</summary>
public sealed record AdminSystemResponse(string ApiStatus, string ApplicationVersion, string Environment, string DatabaseStatus,
    int DatabaseMajorVersion, string? SchemaVersion, int PendingMigrations, string AuditTrail, DateTime CheckedAt);
