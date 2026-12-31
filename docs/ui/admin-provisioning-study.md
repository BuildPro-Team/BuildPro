# Account creation interaction study

Related to #91 and the operator flow in #74. This proposal preserves the original drawer, translations, validation and test scenarios for review. The operator remains responsible for provisioning. No credential form ships with this document.

Review the organization-specific drawer and global user action separately. Carry forward the current revision and session invalidation checks on existing mutations. Before browser issuance, obtain identity-owner approval for the actor and organization matrix, secure delivery, first use, rotation, recovery, throttling and audit.

## Acceptance cases from the local tests

* Reject callers without the required role or tenant scope. Refuse a browser write without CSRF. Reject unexpected JSON properties and ambiguous input.
* Reject disabled organizations, incompatible assignments and invalid input without persisting a partial account. Check length by Unicode scalar and exercise both boundaries.
* Compete two requests with the same canonical email. Only one may commit. Verify rollback and existing account state.
* Check the API error contract and the absence of personal data and credential material from logs, audit events and browser traces.
* Review the drawer using keyboard navigation and Arabic labels. Confirm the fixed organization cannot be changed. Recheck denied, conflict and retry states with synthetic data.

The earlier code replaces portions of the merged server and test suite. Review these excerpts in isolation. Sensitive test literals and host-specific values are omitted. Do not apply them as a patch.

## backend/src/BuildPro.Api/Controllers/AdminController.cs

````diff
@@ -3,6 +3,4 @@
 using System.Text.Json;
 using BuildPro.Api.Authentication;
 using BuildPro.Application.Admin;
 using BuildPro.Domain.Identity;
@@ -21,5 +19,4 @@
 [ApiController, Authorize(Roles = RoleCodes.SystemAdministrator), Route("api/v1/admin")]
 public sealed class AdminController(IAdminQueries queries, IAdminCommands commands, IHostEnvironment environment,
+    ILogger<AdminController> logger) : ControllerBase
 {
@@ -77,3 +74,3 @@
             return Ok(new AdminSystemResponse("AVAILABLE", ApplicationVersion(), environment.EnvironmentName, status.DatabaseStatus,
+                status.DatabaseMajorVersion, status.SchemaVersion, status.PendingMigrations, "SERVER_LOG_ONLY", status.CheckedAt));
         }
@@ -82,17 +79,24 @@

+    /// <summary>
+    /// Creates an active business account with an administrator-entered initial password (approved policy). The password is
+    /// validated, hashed by the existing service and never echoed, logged or returned.
+    /// </summary>
+    [HttpPost("users"), SessionActivity, ProducesResponseType<AdminUser>(201)]
+    public async Task<IActionResult> CreateUser(CancellationToken ct)
     {
         if (Request.Query.Count != 0) return Invalid();
+        var (body, error) = await ReadBody(["fullName", "email", "organizationId", "roles", "password"], ct);
+        if (error is not null) return error;
+        foreach (var field in new[] { "fullName", "email", "organizationId", "password" })
+            if (body.GetProperty(field).ValueKind != JsonValueKind.String) return Validation(field);
+        if (!Guid.TryParseExact(body.GetProperty("organizationId").GetString(), "D", out var organizationId)) return Validation("organizationId");
+        if (body.GetProperty("roles") is not { ValueKind: JsonValueKind.Array } array || array.GetArrayLength() > AdminCodes.Roles.Length
+            || array.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
+            return Validation("roles");
+        var input = new AdminUserCreate(body.GetProperty("fullName").GetString()!, body.GetProperty("email").GetString()!, organizationId,
+            array.EnumerateArray().Select(item => item.GetString()!).ToList(), body.GetProperty("password").GetString()!);
+        var result = await Mutation("user.create", null, () => commands.CreateUserAsync(Actor(), input, ct), "ADMIN_USER_NOT_FOUND");
+        if (result is OkObjectResult { Value: AdminUser created })
+            return Created($"/api/v1/admin/users/{created.UserId}", created);
+        return result;
     }
@@ -110,3 +114,3 @@
         var roles = array.EnumerateArray().Select(item => item.GetString()!).ToList();
+        return await Mutation("user.set-roles", userId, () => commands.SetRolesAsync(Actor(), userId, revision!, new AdminRoleChange(roles), ct),
             "ADMIN_USER_NOT_FOUND");
@@ -122,3 +126,3 @@
         if (body.GetProperty("status") is not { ValueKind: JsonValueKind.String } status) return Validation("status");
+        return await Mutation("user.set-status", userId,
             () => commands.SetUserStatusAsync(Actor(), userId, revision!, new AdminStatusChange(status.GetString()!), ct), "ADMIN_USER_NOT_FOUND");
@@ -135,3 +139,3 @@
         var input = new AdminOrganizationCreate(body.GetProperty("name").GetString()!, body.GetProperty("type").GetString()!);
+        var result = await Mutation("organization.create", null, () => commands.CreateOrganizationAsync(Actor(), input, ct), "ADMIN_ORGANIZATION_NOT_FOUND");
         if (result is OkObjectResult { Value: AdminOrganization created })
@@ -149,3 +153,3 @@
         if (body.GetProperty("status") is not { ValueKind: JsonValueKind.String } status) return Validation("status");
+        return await Mutation("organization.set-status", organizationId,
             () => commands.SetOrganizationStatusAsync(Actor(), organizationId, revision!, new AdminStatusChange(status.GetString()!), ct),
@@ -200,3 +204,3 @@
     /// <summary>Runs one command, maps its outcome and writes a sanitized audit event (identifiers and outcome only).</summary>
+    private async Task<IActionResult> Mutation<T>(string action, Guid? target, Func<Task<AdminCommandResult<T>>> run, string notFoundCode)
         where T : class
@@ -208,3 +212,2 @@
         {
             logger.LogWarning("Admin audit {Action} outcome {Outcome} actor {ActorId} target {TargetId} request {RequestId}",
@@ -213,4 +216,2 @@
         }
         logger.LogInformation("Admin audit {Action} outcome {Outcome} actor {ActorId} target {TargetId} request {RequestId}",
@@ -237,4 +238,4 @@
             AdminCommandStatus.RoleCatalogIncomplete => Failure(409, "ADMIN_ROLE_CATALOG_INCOMPLETE", "The role catalog lacks a requested role."),
+            AdminCommandStatus.DuplicateEmail => Failure(409, "ADMIN_DUPLICATE_EMAIL", "An account with this email address already exists.", result.Field),
+            AdminCommandStatus.PasswordRejected => PasswordRejected(result.Reason),
             _ => Unavailable()
@@ -302,2 +303,9 @@

+    private IActionResult PasswordRejected(string? reason)
+    {
+        var problem = Failure(422, "ADMIN_PASSWORD_REJECTED", "The initial password does not meet the credential policy.", "password");
+        ((ProblemDetails)problem.Value!).Extensions["reason"] = reason; // A fixed policy code; the password is never echoed.
+        return problem;
+    }
+
     private IActionResult Invalid() => Failure(400, "ADMIN_INVALID_REQUEST", "Check the administration request.");
@@ -323,3 +331 @@
     int DatabaseMajorVersion, string? SchemaVersion, int PendingMigrations, string AuditTrail, DateTime CheckedAt);
````

## backend/src/BuildPro.Application/Admin/AdminCommands.cs

````diff
@@ -1,4 +1,4 @@
+using System.Globalization;
 using System.Security.Cryptography;
 using System.Text;
 using BuildPro.Domain.Identity;
@@ -6,2 +6,8 @@
 namespace BuildPro.Application.Admin;
+
+// Platform administration mutations. Only organization-bound business accounts and organizations can be changed:
+// platform (System Administrator) accounts are read-only here, so the API cannot lock out the acting administrator,
+// remove the last administrator or grant platform access. Initial administrator creation stays with the operator
+// bootstrap tool. Business accounts are created with an administrator-entered initial password under the approved
+// InitialPasswordPolicy; it is hashed immediately and never returned, logged or stored in plaintext.

@@ -12,2 +18,13 @@
 public sealed record AdminOrganizationCreate(string Name, string Type);
+
+/// <summary>Business-account creation input. A class, not a record, so no generated ToString can expose the password.</summary>
+public sealed class AdminUserCreate(string fullName, string email, Guid organizationId, IReadOnlyList<string> roles, string password)
+{
+    public string FullName { get; } = fullName;
+    public string Email { get; } = email;
+    public Guid OrganizationId { get; } = organizationId;
+    public IReadOnlyList<string> Roles { get; } = roles;
+    public string Password { get; } = password;
+    public override string ToString() => nameof(AdminUserCreate);
+}

@@ -27,9 +44,13 @@
     RoleCatalogIncomplete,
+    DuplicateEmail,
+    PasswordRejected,
 }

+/// <summary>Outcome of one administrative command. <see cref="Revision"/> is set with a versioned success.</summary>
+/// <summary>Outcome of one administrative command. <see cref="Reason"/> is a fixed code (for example a password-policy reason).</summary>
+public sealed record AdminCommandResult<T>(AdminCommandStatus Status, T? Value = null, string? Revision = null, string? Field = null,
+    string? Reason = null) where T : class
 {
     public bool IsSuccess => Status == AdminCommandStatus.Success;
+    public static AdminCommandResult<T> Fail(AdminCommandStatus status, string? field = null, string? reason = null) => new(status, null, null, field, reason);
 }
@@ -43,2 +64,5 @@
     Task<AdminCommandResult<AdminUser>> SetUserStatusAsync(AdminActor actor, Guid userId, string expectedRevision, AdminStatusChange change, CancellationToken ct);
+
+    /// <summary>Creates an ACTIVE business account in an active organization with eligible business roles only.</summary>
+    Task<AdminCommandResult<AdminUser>> CreateUserAsync(AdminActor actor, AdminUserCreate input, CancellationToken ct);

@@ -62,3 +86,3 @@

+/// <summary>Opaque ETag revisions. Each one covers the row's xmin plus the state the command validates.</summary>
 public static class AdminRevision
@@ -68,12 +92,8 @@

+    public static string ForUser(Guid userId, long xmin, Guid? organizationId, string status, IEnumerable<string> roles) =>
+        Create(UserPrefix, userId.ToString("D"), xmin.ToString(CultureInfo.InvariantCulture), organizationId?.ToString("D") ?? "-",
+            status, string.Join(",", roles.Order(StringComparer.Ordinal)));

+    public static string ForOrganization(Guid organizationId, long xmin, string name, string type, string status) =>
+        Create(OrganizationPrefix, organizationId.ToString("D"), xmin.ToString(CultureInfo.InvariantCulture), name, type, status);

@@ -94,5 +114,5 @@

+    private static string Create(string prefix, params string[] values)
     {
+        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(prefix + "\n" + string.Join("\n", values.Select(v => v.Length + ":" + v))));
         return prefix + "." + Convert.ToBase64String(digest).TrimEnd('=').Replace('+', '-').Replace('/', '_');
````

## backend/src/BuildPro.Application/Identity/InitialPasswordPolicy.cs

````diff
@@ -0,0 +1,53 @@
+using System.Buffers;
+using System.Globalization;
+using System.Text;
+
+namespace BuildPro.Application.Identity;
+
+/// <summary>
+/// Approved initial-password policy for administrator-created business accounts. The rules are the operator
+/// provisioning tool's credential policy (scripts/account-provisioning PasswordPolicy); after branch integration that
+/// tool should delegate to this class so one rule set remains. Hashing always uses <see cref="IPasswordHashingService"/>.
+/// The password is never echoed: callers receive a fixed reason code only.
+/// </summary>
+public static class InitialPasswordPolicy
+{
+    public const int MinimumLength = 15;
+    public const int MaximumLength = 128;
+
+    public const string TooShort = "TOO_SHORT";
+    public const string TooLong = "TOO_LONG";
+    public const string InvalidCharacters = "INVALID_CHARACTERS";
+    public const string SurroundingWhitespace = "SURROUNDING_WHITESPACE";
+    public const string Common = "COMMON";
+    public const string MatchesIdentity = "MATCHES_IDENTITY";
+
+    private static readonly HashSet<string> Weak = new(StringComparer.OrdinalIgnoreCase)
+    {
+        "123456789012345", "passwordpassword", "qwertyuiopasdfgh", "buildprobuildpro"
+    };
+
+    /// <summary>Returns a fixed reason code, or null when the password is acceptable.</summary>
+    public static string? Problem(string? password, string? email, string? fullName)
+    {
+        if (string.IsNullOrEmpty(password)) return TooShort;
+        var length = 0;
+        for (var remaining = password.AsSpan(); !remaining.IsEmpty; length++)
+        {
+            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != OperationStatus.Done) return InvalidCharacters;
+            if (Rune.IsControl(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format or UnicodeCategory.OtherNotAssigned)
+                return InvalidCharacters;
+            remaining = remaining[consumed..];
+        }
+        if (length < MinimumLength) return TooShort;
+        if (length > MaximumLength) return TooLong;
+        if (password.Trim().Length != password.Length) return SurroundingWhitespace;
+        if (Weak.Contains(password)) return Common;
+        var localPart = email?.Split('@', 2)[0];
+        if (string.Equals(password, email, StringComparison.OrdinalIgnoreCase)
+            || string.Equals(password, localPart, StringComparison.OrdinalIgnoreCase)
+            || string.Equals(password, fullName, StringComparison.OrdinalIgnoreCase))
+            return MatchesIdentity;
+        return null;
+    }
+}
````

## backend/src/BuildPro.Infrastructure/Admin/PostgresAdminCommands.cs

````diff
@@ -4,5 +4,4 @@
 using BuildPro.Application.Admin;
+using BuildPro.Application.Identity;
 using BuildPro.Domain.Identity;
 using BuildPro.Infrastructure.Persistence;
@@ -29,3 +28,4 @@
 /// </summary>
+internal sealed class PostgresAdminCommands(IDbContextFactory<BuildProDbContext>? factory = null, TimeProvider? clock = null,
+    IPasswordHashingService? hasher = null) : IAdminCommands
 {
@@ -87,2 +87,49 @@

+    public Task<AdminCommandResult<AdminUser>> CreateUserAsync(AdminActor actor, AdminUserCreate input, CancellationToken ct)
+    {
+        var fullName = input.FullName?.Trim();
+        if (string.IsNullOrEmpty(fullName) || fullName.Length > 200 || HasControl(fullName))
+            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "fullName"));
+        if (!IsEmail(input.Email)) return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "email"));
+        if (input.OrganizationId == Guid.Empty) return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "organizationId"));
+        var roles = input.Roles;
+        if (roles is null || roles.Count == 0 || roles.Count > AdminCodes.Roles.Length || roles.Distinct(StringComparer.Ordinal).Count() != roles.Count
+            || roles.Any(role => !AdminCodes.Roles.Contains(role)))
+            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "roles"));
+        if (roles.Contains(RoleCodes.SystemAdministrator))
+            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.RoleNotEligible, "roles"));
+        if (InitialPasswordPolicy.Problem(input.Password, input.Email, fullName) is { } reason)
+            return Task.FromResult(AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.PasswordRejected, "password", reason));
+        if (hasher is null) throw new AdminUnavailableException();
+        var hash = hasher.Hash(input.Password); // The existing hashing service; the plaintext is not kept beyond this call.
+
+        return Execute<AdminUser>(actor, async db =>
+        {
+            // Shared lock: the organization cannot be deactivated or retyped until the account and its roles commit.
+            var locked = await db.Database.SqlQuery<Guid>(
+                $"SELECT organization_id AS \"Value\" FROM organizations WHERE organization_id = {input.OrganizationId} FOR SHARE").ToListAsync(ct);
+            if (locked.Count == 0) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.Invalid, "organizationId");
+            var organization = await db.Organizations.SingleAsync(org => org.Id == input.OrganizationId, ct);
+            if (organization.Status != OrganizationStatus.Active) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.OrganizationInactive);
+            if (!AdminRoleRules.IsEligible(organization.Type, roles)) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.RoleNotEligible, "roles");
+            var catalog = await db.Roles.Where(role => roles.Contains(role.Code)).ToListAsync(ct);
+            if (catalog.Count != roles.Count) return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.RoleCatalogIncomplete);
+
+            var user = User.CreateBusinessUser(organization, fullName, input.Email, hash, UserStatus.Active, _clock);
+            foreach (var role in catalog) user.AssignRole(role, _clock);
+            db.Users.Add(user);
+            try
+            {
+                // ux_users_email on the PostgreSQL-canonical email is the authoritative, race-free duplicate check.
+                await db.SaveChangesAsync(ct);
+            }
+            catch (DbUpdateException exception) when (exception.InnerException is PostgresException
+                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_users_email" })
+            {
+                return AdminCommandResult<AdminUser>.Fail(AdminCommandStatus.DuplicateEmail, "email");
+            }
+            return await UserResultAsync(db, user.Id, ct);
+        }, ct);
+    }
+
     public Task<AdminCommandResult<AdminOrganization>> CreateOrganizationAsync(AdminActor actor, AdminOrganizationCreate input, CancellationToken ct)
@@ -123,5 +170,3 @@
             if (current is null) return AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.NotFound);
+            if (!AdminRevision.Matches(expectedRevision, current.Value.Revision))
                 return AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.StaleRevision);
@@ -129,11 +174,2 @@
             if (organization.Status == status) return AdminCommandResult<AdminOrganization>.Fail(AdminCommandStatus.NoChange);

@@ -168,6 +204,5 @@
             return (null, AdminCommandStatus.PlatformAccountProtected);
+        var revision = AdminRevision.ForUser(user.Id, await AdminRows.UserXminAsync(db, user.Id, ct), user.OrganizationId,
+            AdminCodes.Status(user.Status), user.Roles.Select(assignment => assignment.Role.Code));
+        return AdminRevision.Matches(expectedRevision, revision) ? (user, null) : (null, AdminCommandStatus.StaleRevision);
     }
@@ -184,3 +219,3 @@
             ?? throw new InvalidOperationException("Saved organization is missing.");
+        return new(AdminCommandStatus.Success, loaded.Organization, loaded.Revision);
     }
@@ -228,2 +263,11 @@

+    /// <summary>Syntactic screening only; canonicalization and uniqueness stay with PostgreSQL (lower/btrim, ux_users_email).</summary>
+    private static bool IsEmail(string? value)
+    {
+        if (value is null) return false;
+        var at = value.IndexOf('@');
+        return value.Length is > 0 and <= 254 && at > 0 && at == value.LastIndexOf('@') && at < value.Length - 1
+            && !value.Any(char.IsWhiteSpace) && !HasControl(value) && value[(at + 1)..].Contains('.');
+    }
+
     private static bool HasControl(string value) => value.EnumerateRunes().Any(rune => Rune.IsControl(rune)
````

## backend/tests/BuildPro.IntegrationTests/Admin/AdminApiMutationTests.cs

- Unauthorized callers cannot create accounts
- Browser sessions require csrf for creation
- Creation bodies are strict
- Creation outcomes map to sanitized problems

## backend/tests/BuildPro.IntegrationTests/Admin/AdminCommandPostgresTests.cs

- Review form field allowlisting, invalid submission feedback, sanitized rejection and retry with a synthetic identity.

## backend/tests/BuildPro.UnitTests/Identity/InitialPasswordPolicyTests.cs

- Counts unicode scalars and bounds the length

## web/e2e/admin-integration.spec.js

- Review form field allowlisting, invalid submission feedback, sanitized rejection and retry with a synthetic identity.

## web/src/features/admin-workspace/AdminOrganizations.jsx

````diff
@@ -1 +1,2 @@
+import { RecordImage } from '../../components/RecordImage.jsx'
 import { useCallback, useId, useState } from 'react'
@@ -7,4 +8,5 @@
 import { adminPageSizes } from './adminApi.js'
+import { AccountStatus, IntegrationRequired, OrgType, OrganizationVisual, RoleBadges } from './AdminKit.jsx'
 import { followAdminLink } from './adminHelpers.js'
+import { ProvisionDrawer } from './AdminUsers.jsx'

@@ -59,5 +61,6 @@
   const ids = useId()
+  const live = typeof source.createOrganization === 'function'
   const [name, setName] = useState(''); const [type, setType] = useState(organizationTypes[0])
   const [pending, setPending] = useState(false); const [error, setError] = useState(null)
+  const ready = live && name.trim().length > 0 && !pending
   const submit = async event => {
@@ -68,6 +71,6 @@
   }
+  return <Drawer kicker={live ? t('New tenant') : t('Organization preview')} title={t('Create Organization')} onClose={onClose} busy={pending}
     footer={<><button type="button" className="aw-btn aw-btn--secondary" onClick={onClose} disabled={pending}>{t('Close')}</button>
       <button type="submit" form={ids + '-form'} className="aw-btn aw-btn--primary" disabled={!ready}>{pending ? t('Saving…') : t('Create Organization')}</button></>}>
+    {live ? <p className="aw-small aw-muted">{t('The organization is created as active. Member accounts are provisioned separately.')}</p> : <IntegrationRequired />}
     {error && <Notice tone="error">{t(error.message)}</Notice>}
@@ -75,4 +78,4 @@
       <div className="aw-field"><label htmlFor={ids + '-name'}>{t('Organization name')}</label><input id={ids + '-name'} maxLength={200} autoComplete="off" required value={name}
+        disabled={!live || pending} aria-invalid={error?.fields?.includes('name') || undefined} onChange={event => setName(event.target.value)} /></div>
+      <div className="aw-field"><label htmlFor={ids + '-type'}>{t('Organization type')}</label><select id={ids + '-type'} value={type} disabled={!live || pending}
         aria-invalid={error?.fields?.includes('type') || undefined} onChange={event => setType(event.target.value)}>{organizationTypes.map(key => <option key={key} value={key}>{t(typeNames[key])}</option>)}</select></div>
@@ -84,3 +87,3 @@
 export function OrganizationWorkspace({ source, organizationId, link }) {
+  const [provisioning, setProvisioning] = useState(false); const [statusChange, setStatusChange] = useState(false)
   const [pending, setPending] = useState(false); const [failure, setFailure] = useState(null); const [done, setDone] = useState(null)
@@ -95,5 +98,6 @@
   const { organization, members, roleAssignments, revision } = read.data
+  const live = typeof source.setOrganizationStatus === 'function'
   const nextStatus = organization.status === 'ACTIVE' ? 'INACTIVE' : 'ACTIVE'
   const changeStatus = async () => {
+    if (pending || !live) return
     setPending(true); setFailure(null)
@@ -112,4 +116,6 @@
         <p className="aw-meta-row"><OrgType type={organization.type} /><OrgStatus status={organization.status} /><ShortId value={organization.organizationId} /></p>
+        <RecordImage kind="organizations" id={organization.organizationId} className="bp-record-mark" alt={t('Organization logo')} />
         <h1 id="org-title" tabIndex={-1}><bdi>{organization.name}</bdi></h1>
         <div className="aw-actions">
+          <button type="button" className="aw-btn aw-btn--accent" onClick={() => setProvisioning(true)}><Symbol name="add" size={16} /><span>{t('Provision User')}</span></button>
           <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { setDone(null); setFailure(null); setStatusChange(true) }}>{organization.status === 'ACTIVE' ? t('Deactivate organization') : t('Activate organization')}</button>
@@ -118,2 +124,3 @@
     </section>
+    <RecordImage kind="organizations" id={organization.organizationId} edit hidePicture />
     {done && <Notice tone="success">{t(done)}</Notice>}
@@ -141,10 +148,12 @@
     </div>
+    {provisioning && <ProvisionDrawer source={source} organizations={[]} fixedOrganization={organization} onClose={() => setProvisioning(false)}
+      onCreated={() => { setProvisioning(false); setDone('Account created. Hand over the initial password in person or by phone.'); read.reload() }} />}
     {statusChange && <Dialog title={t('Change organization status?')} onCancel={() => setStatusChange(false)} busy={pending} actions={<>
       <button type="button" className="aw-btn aw-btn--secondary" onClick={() => setStatusChange(false)} disabled={pending}>{t('Close')}</button>
+      <button type="button" className={`aw-btn ${nextStatus === 'INACTIVE' ? 'aw-btn--danger' : 'aw-btn--primary'}`} disabled={!live || pending} onClick={changeStatus}>{pending ? t('Saving…') : t('Change status')}</button></>}>
       <p className="aw-strong"><bdi>{organization.name}</bdi></p>
       <p>{t('Organization status controls tenant-level access. Individual account statuses would not be changed silently.')}</p>
+      {live ? <p className="aw-small">{nextStatus === 'INACTIVE'
         ? t('Deactivation signs every member out and blocks sign-in until the organization is activated again. Accounts, roles, projects and records are kept.')
+        : t('Activation lets members with active accounts sign in again. Previously ended sessions are not restored.')}</p> : <IntegrationRequired />}
       {failure && <Notice tone="error" action={failure.status === 412 ? <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { setStatusChange(false); read.reload() }}>{t('Reload latest')}</button> : null}>{t(failure.message)}</Notice>}
````

## web/src/features/admin-workspace/AdminUsers.jsx

````diff
@@ -7,3 +7,3 @@
 import { adminPageSizes } from './adminApi.js'
+import { AccountStatus, IdentityKind, IntegrationRequired, RoleBadges } from './AdminKit.jsx'
 import { followAdminLink, useOrganizationOptions } from './adminHelpers.js'
@@ -13,6 +13,6 @@

+/** AD-02 · User Management. Server-side search, filters and pagination; business accounts are created through the Admin API. */
 export function UserManagement({ source, link }) {
   const [query, setQuery] = useState({ status: 'ALL', search: '', organizationId: 'ALL', role: 'ALL', page: 1 })
+  const [term, setTerm] = useState(''); const [selected, setSelected] = useState(null); const [provisioning, setProvisioning] = useState(false)
   const ids = useId()
@@ -29,2 +29,3 @@
   const organizations = useOrganizationOptions(source)
+  const [created, setCreated] = useState(null)
   const rows = useMemo(() => read.data?.data ?? [], [read.data])
@@ -38,2 +39,3 @@
         <p className="aw-lede">{t('Directory of platform accounts and business identities across construction companies and supplier organizations.')}</p></div>
+      <div className="aw-banner__figure"><button type="button" className="aw-btn aw-btn--primary" onClick={() => { setCreated(null); setProvisioning(true) }}><Symbol name="add" size={18} /><span>{t('Provision User')}</span></button></div>
       <div className="aw-banner__tools">
@@ -43,2 +45,4 @@
     </section>
+    {created && <Notice tone="success" action={<a className="aw-btn aw-btn--secondary" href={link(`users/${created.userId}`)} onClick={followAdminLink}>{t('Open full profile')}</a>}>
+      {t('Account {name} was created. Hand over the initial password in person or by phone.', { name: created.fullName })}</Notice>}
     <div className="ad-filters">
@@ -85,3 +89,90 @@
     </div>
+    {provisioning && <ProvisionDrawer source={source} organizations={organizations} fixedOrganization={null} onClose={() => setProvisioning(false)}
+      onCreated={user => { setProvisioning(false); setCreated(user); read.reload(); countsRead.reload() }} />}
   </div>
+}
+
+const passwordLength = value => [...value].length
+
+/**
+ * Business-account creation with an administrator-entered initial password (approved policy). The server validates and
+ * hashes it; the browser keeps it only in this drawer's state, never in storage, and discards it on success or close.
+ * Without the live Admin API (the design preview) the form stays a disabled illustration.
+ */
+export function ProvisionDrawer({ source, organizations, fixedOrganization, onClose, onCreated }) {
+  const ids = useId()
+  const live = typeof source?.createUser === 'function'
+  const choices = live ? organizations.filter(row => row.status === 'ACTIVE') : organizations
+  const [organizationId, setOrganizationId] = useState(fixedOrganization?.organizationId ?? (live ? '' : 'PLATFORM'))
+  const organization = fixedOrganization ?? organizations.find(row => row.organizationId === organizationId) ?? null
+  const [fullName, setFullName] = useState(''); const [email, setEmail] = useState(''); const [roles, setRoles] = useState([])
+  const [password, setPassword] = useState(''); const [confirm, setConfirm] = useState('')
+  const [pending, setPending] = useState(false); const [error, setError] = useState(null); const [touched, setTouched] = useState(false)
+  const eligible = organization ? eligibleRoles(organization).filter(role => role !== platformRole) : []
+  const chosen = roles.filter(role => eligible.includes(role))
+  const length = passwordLength(password)
+  const problems = {
+    fullName: !fullName.trim(), email: !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email), organizationId: !organization || organization.status !== 'ACTIVE',
+    roles: chosen.length === 0, password: length < 15 || length > 128 || password.trim() !== password, confirm: confirm !== password,
+  }
+  const ready = live && !pending && !Object.values(problems).some(Boolean)
+  const close = () => { setPassword(''); setConfirm(''); onClose() }
+  const invalid = field => (touched && problems[field]) || error?.fields?.includes(field) || undefined
+  const submit = async event => {
+    event.preventDefault(); setTouched(true)
+    if (!ready) return
+    setPending(true); setError(null)
+    try {
+      const created = await source.createUser({ fullName: fullName.trim(), email, organizationId: organization.organizationId, roles: chosen, password })
+      setPassword(''); setConfirm('')
+      onCreated?.(created)
+    } catch (failure) { setError(failure); setPassword(''); setConfirm('') } finally { setPending(false) }
+  }
+  if (!live) return <Drawer kicker={t('Provisioning preview')} title={fixedOrganization ? t('Provision user for {organization}', { organization: fixedOrganization.name }) : t('Create platform user')} onClose={onClose}
+    footer={<><button type="button" className="aw-btn aw-btn--secondary" onClick={onClose}>{t('Close')}</button>
+      <button type="button" className="aw-btn aw-btn--primary" disabled aria-describedby={ids + '-blocked'}>{t('Provision user')}</button></>}>
+    <IntegrationRequired>{t('Account creation needs the live Admin API. No password, token or invitation is generated.')}</IntegrationRequired>
+    <p className="sr-only" id={ids + '-blocked'}>{t('Provisioning is unavailable until the backend supports it.')}</p>
+    <div className="aw-form">
+      <div className="aw-field"><label htmlFor={ids + '-name'}>{t('Full name')}</label><input id={ids + '-name'} maxLength={200} autoComplete="off" /></div>
+      <div className="aw-field"><label htmlFor={ids + '-email'}>{t('Email address')}</label><input id={ids + '-email'} type="email" maxLength={254} autoComplete="off" /></div>
+      {!fixedOrganization && <div className="aw-field"><label htmlFor={ids + '-org'}>{t('Organization association')}</label>
+        <select id={ids + '-org'} value={organizationId} onChange={event => setOrganizationId(event.target.value)}>
+          <option value="PLATFORM">{t('Platform account (no organization)')}</option>
+          {organizations.map(row => <option key={row.organizationId} value={row.organizationId}>{row.name}</option>)}</select></div>}
+      <fieldset className="ad-eligible"><legend>{t('Eligible roles')}</legend>
+        {eligibleRoles(organization).map(role => <label key={role} className="ad-check"><input type="checkbox" disabled /> {t(roleNames[role])}</label>)}
+        <p className="aw-small aw-muted">{organization ? t('Roles are limited by the organization type.') : t('Platform accounts can hold only System Administrator.')}</p></fieldset>
+    </div>
+  </Drawer>
+  return <Drawer kicker={t('New business account')} title={fixedOrganization ? t('Provision user for {organization}', { organization: fixedOrganization.name }) : t('Provision business account')}
+    onClose={close} busy={pending}
+    footer={<><button type="button" className="aw-btn aw-btn--secondary" onClick={close} disabled={pending}>{t('Close')}</button>
+      <button type="submit" form={ids + '-form'} className="aw-btn aw-btn--primary" disabled={pending || (touched && !ready)}>{pending ? t('Saving…') : t('Provision user')}</button></>}>
+    <Notice>{t('The account is created active with the initial password you enter. Hand it to its holder in person or by phone, never by email or chat. BuildPro has no self-service password change; the platform operator can replace a password with the provisioning tool.')}</Notice>
+    {error && <Notice tone="error">{t(error.message)}</Notice>}
+    <form id={ids + '-form'} className="aw-form" onSubmit={submit} noValidate autoComplete="off">
+      <div className="aw-field"><label htmlFor={ids + '-name'}>{t('Full name')}</label><input id={ids + '-name'} maxLength={200} autoComplete="off" required value={fullName}
+        disabled={pending} aria-invalid={invalid('fullName')} onChange={event => setFullName(event.target.value)} /></div>
+      <div className="aw-field"><label htmlFor={ids + '-email'}>{t('Email address')}</label><input id={ids + '-email'} type="email" maxLength={254} autoComplete="off" required value={email}
+        disabled={pending} aria-invalid={invalid('email')} onChange={event => setEmail(event.target.value)} /></div>
+      {!fixedOrganization && <div className="aw-field"><label htmlFor={ids + '-org'}>{t('Organization association')}</label>
+        <select id={ids + '-org'} value={organizationId} disabled={pending} aria-invalid={invalid('organizationId')} onChange={event => { setOrganizationId(event.target.value); setRoles([]) }}>
+          <option value="">{t('Choose an active organization')}</option>
+          {choices.map(row => <option key={row.organizationId} value={row.organizationId}>{row.name}</option>)}</select></div>}
+      {fixedOrganization && fixedOrganization.status !== 'ACTIVE' && <Notice tone="warning">{t('The organization is inactive. Activate the organization first.')}</Notice>}
+      <fieldset className="ad-eligible" aria-invalid={invalid('roles')}><legend>{t('Eligible roles')}</legend>
+        {eligible.map(role => <label key={role} className="ad-check"><input type="checkbox" checked={chosen.includes(role)} disabled={pending}
+          onChange={() => setRoles(value => value.includes(role) ? value.filter(item => item !== role) : [...value, role])} /> {t(roleNames[role])}</label>)}
+        <p className="aw-small aw-muted">{organization ? t('Roles are limited by the organization type.') : t('Choose an organization to see its eligible roles.')}</p></fieldset>
+      <div className="aw-field"><label htmlFor={ids + '-password'}>{t('Initial password')}</label>
+        <input id={ids + '-password'} type="password" autoComplete="new-password" maxLength={256} value={password} disabled={pending} aria-invalid={invalid('password')}
+          aria-describedby={ids + '-rules'} onChange={event => setPassword(event.target.value)} />
+        <p className="aw-small aw-muted" id={ids + '-rules'}>{t('15–128 characters, no leading or trailing spaces, not a common value and different from the name and email.')}</p></div>
+      <div className="aw-field"><label htmlFor={ids + '-confirm'}>{t('Confirm initial password')}</label>
+        <input id={ids + '-confirm'} type="password" autoComplete="new-password" maxLength={256} value={confirm} disabled={pending} aria-invalid={invalid('confirm')}
+          onChange={event => setConfirm(event.target.value)} />
+        {touched && problems.confirm && <p className="aw-field-error" role="alert">{t('The two passwords do not match.')}</p>}</div>
+    </form>
+  </Drawer>
 }
@@ -107,4 +198,5 @@
   const transitions = accountStatuses.filter(status => status !== user.status)
+  const live = typeof source.setUserStatus === 'function' && typeof source.setUserRoles === 'function'
   const platformAccount = !organization || user.roles.includes(platformRole)
+  const editable = live && !platformAccount
   const confirmed = (updated, message) => { read.replace(updated); countsRead.reload(); setDone(message) }
@@ -132,3 +224,4 @@
         })}</ul>
+        <Notice>{live ? t('Server-enforced safeguards: platform accounts keep System Administrator and cannot be changed here; role eligibility follows the organization type.')
+          : t('Proposed server safeguards: platform accounts keep System Administrator; role eligibility follows the organization type. These checks must be enforced by the backend.')}</Notice>
       </section>
@@ -136,11 +229,14 @@
         <p className="aw-label">{t('Security-sensitive operations')}</p><h2 id="lifecycle-title">{t('Account lifecycle controls')}</h2>
+        <p className="aw-small aw-muted">{live ? t('Status changes are confirmed, validated by the server and sign the account out of every active session. Reactivation never restores old sessions.')
+          : t('Status changes would require confirmation, server-side validation and session revocation. They are unavailable until Admin lifecycle APIs exist.')}</p>
+        {guards.self && <Notice tone="warning">{live ? t('Enforced safeguard: administrators cannot change their own account status (self-lockout prevention).')
+          : t('Proposed safeguard: administrators cannot change their own account status (self-lockout prevention).')}</Notice>}
+        {guards.lastActiveAdmin && <Notice tone="warning">{live ? t('Enforced safeguard: the last active System Administrator cannot be deactivated or suspended.')
+          : t('Proposed safeguard: the last active System Administrator cannot be deactivated or suspended.')}</Notice>}
+        {live && platformAccount && <Notice tone="warning">{t('Platform administrator accounts are managed only with the operator bootstrap tool.')}</Notice>}
         <div className="aw-actions">{transitions.map(status => <button key={status} type="button" className={`aw-btn ${status === 'SUSPENDED' ? 'aw-btn--danger-outline' : 'aw-btn--secondary'}`}
+          disabled={live && platformAccount} onClick={() => { setDone(null); setProposed(status) }}>{status === 'ACTIVE' ? t('Activate account') : status === 'INACTIVE' ? t('Deactivate account') : t('Suspend account')}</button>)}</div>
       </section>
     </div>
+    {rolesOpen && <RolesDrawer user={user} eligible={eligible} editable={editable && user.status === 'ACTIVE' && organization?.status === 'ACTIVE'} live={live}
       source={source} onClose={() => setRolesOpen(false)} onReload={read.reload}
@@ -153,3 +249,3 @@
 /** Confirmed role replacement. Only the organization type's business roles can be chosen; the server re-validates. */
+function RolesDrawer({ user, eligible, editable, live, source, onClose, onSaved, onReload }) {
   const [selected, setSelected] = useState(() => user.roles.filter(role => eligible.includes(role) && role !== platformRole))
@@ -159,3 +255,3 @@
   const submit = async () => {
+    if (pending || !changed) return
     setPending(true); setError(null)
@@ -166,3 +262,3 @@
       <button type="button" className="aw-btn aw-btn--primary" disabled={!editable || !changed || pending} onClick={submit}>{pending ? t('Saving…') : t('Update roles')}</button></>}>
+    {!live ? <IntegrationRequired /> : !editable && <Notice tone="warning">{user.roles.includes(platformRole) || !user.organization
       ? t('Platform administrator accounts are managed only with the operator bootstrap tool.')
@@ -178,3 +274,3 @@

+/** Confirmed lifecycle change; disabled for platform accounts and for the read-only preview. */
 function StatusDialog({ user, proposed, editable, source, onClose, onSaved, onReload }) {
@@ -182,3 +278,3 @@
   const submit = async () => {
+    if (pending) return
     setPending(true); setError(null)
@@ -192,3 +288,4 @@
       <div className="aw-kv"><dt>{t('Proposed status')}</dt><dd><AccountStatus status={proposed} /></dd></div></dl>
+    {editable ? <p className="aw-small">{t('The account will be signed out of every active session. Roles, project memberships and records are kept.')}</p>
+      : <IntegrationRequired>{t('No status change is made. A future Admin lifecycle API must validate the change, enforce the safeguards and revoke affected sessions.')}</IntegrationRequired>}
     {error && <Notice tone="error" action={error.status === 412 ? <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { onClose(); onReload() }}>{t('Reload latest')}</button> : null}>{t(error.message)}</Notice>}
````

## web/src/features/admin-workspace/adminApi.js

````diff
@@ -75,3 +75,2 @@
   ADMIN_ROLE_NOT_ELIGIBLE: 'These roles are not eligible for this organization type.',
   ADMIN_ORGANIZATION_INACTIVE: 'The organization is inactive. Activate the organization first.',
@@ -81,2 +80,4 @@
   AUTH_CSRF_INVALID: 'Your security token expired. Try again.',
+  ADMIN_DUPLICATE_EMAIL: 'An account with this email address already exists.',
+  ADMIN_PASSWORD_REJECTED: 'The initial password does not meet the credential policy.',
 }
@@ -84,3 +85,3 @@
   412: mutationMessages.ADMIN_VERSION_CONFLICT, 422: mutationMessages.ADMIN_VALIDATION_FAILED, 428: mutationMessages.ADMIN_VERSION_CONFLICT }
+const fields = ['roles', 'status', 'name', 'type', 'fullName', 'email', 'organizationId', 'password']

@@ -91,3 +92,3 @@
     databaseStatus: oneOf(value.databaseStatus, ['AVAILABLE']), databaseMajorVersion: count(value.databaseMajorVersion), schemaVersion: optional(value.schemaVersion ?? null),
+    pendingMigrations: count(value.pendingMigrations), auditTrail: oneOf(value.auditTrail, ['SERVER_LOG_ONLY']), checkedAt: instant(value.checkedAt) }
 }
@@ -124,2 +125,3 @@
   return {
+    kind: 'live',
     dashboard: signal => get('/admin/dashboard', signal, parseDashboard),
@@ -130,9 +132,4 @@
     system: signal => get('/admin/system', signal, system),
+    createUser: ({ fullName, email, organizationId, roles, password }) => mutate('/admin/users', 'POST',
+      { fullName, email, organizationId: id(organizationId), roles: roles.map(role => oneOf(role, businessRoles)), password }, null, parseUser),
     setUserRoles: (userId, revision, roles) => mutate(`/admin/users/${id(userId)}/roles`, 'PUT', { roles: roles.map(role => oneOf(role, businessRoles)) }, revision, parseUser),
````

## web/src/features/admin-workspace/adminApi.test.js

- Review form field allowlisting, invalid submission feedback, sanitized rejection and retry with a synthetic identity.

## web/src/i18n/ar.admin.js

````diff
@@ -1,2 +1,3 @@
+// Arabic translations for the System Administrator workspace (merged into `arabic` by ar.js; existing keys keep
+// precedence). Strings used only by the local Admin design preview live in admin-preview/ar.preview.js.
 export const adminArabic = {
@@ -41,2 +42,3 @@
   "Create platform user": "إنشاء مستخدم منصة",
+  "Credential provisioning (invitation link or temporary password) is an unresolved product decision and needs a future Admin API. No password, token or invitation is generated.": "إصدار بيانات الدخول (رابط دعوة أو كلمة مرور مؤقتة) قرار منتج لم يُحسم ويحتاج واجهة إدارة مستقبلية. لا تُنشأ أي كلمة مرور أو رمز أو دعوة.",
   "D · Configuration readiness": "د · جاهزية الإعدادات",
@@ -116,3 +118,7 @@
   "Proposed status": "الحالة المقترحة",
+  "Provision User": "إصدار مستخدم",
+  "Provision user": "إصدار مستخدم",
+  "Provision user for {organization}": "إصدار مستخدم لـ {organization}",
   "Provisioning is unavailable until the backend supports it.": "الإصدار غير متاح حتى يدعمه الخادم.",
+  "Provisioning preview": "معاينة الإصدار",
   "React Web · Flutter Mobile": "ويب React · جوال Flutter",
@@ -149,2 +155,3 @@
   "System Settings": "إعدادات النظام",
+  "Telemetry not configured": "القياسات غير مهيأة",
   "Telemetry source": "مصدر القياسات",
@@ -229,2 +236,5 @@
   "Idle and absolute session expiry exist; runtime editing is not exposed.": "يوجد انتهاء للجلسة عند الخمول وانتهاء مطلق؛ ولا يتاح تعديله أثناء التشغيل.",
+  "Credential provisioning mode": "نمط إصدار بيانات الدخول",
+  "Invitation links versus temporary passwords awaits a product decision.": "الاختيار بين روابط الدعوة وكلمات المرور المؤقتة ينتظر قرار المنتج.",
+  "Audit log retention and archival": "الاحتفاظ بسجلات التدقيق وأرشفتها",
   "Observability storage and retention are outside current endpoints.": "تخزين المراقبة والاحتفاظ بها خارج نقاط الواجهة الحالية.",
@@ -267,3 +277,3 @@
   "account": "الحساب",
+  "System Administrator accounts manage platform identities and organizations; business workspaces are not available to them.": "تدير حسابات مسؤول النظام هويات المنصة والمؤسسات؛ ومساحات عمل الأعمال غير متاحة لها.",
   "Back to Admin Dashboard": "العودة إلى لوحة الإدارة",
@@ -293,2 +303,3 @@
   "Account role, account status and organization changes": "تغييرات أدوار الحسابات وحالاتها والمؤسسات",
+  "Accounts are created with the operator provisioning tool until the initial-credential policy (invitation link or temporary password) is approved. No password, token or invitation is generated.": "تُنشأ الحسابات بأداة التزويد الخاصة بالمشغّل إلى أن تُعتمد سياسة بيانات الاعتماد الأولية (رابط دعوة أو كلمة مرور مؤقتة). لا تُنشأ أي كلمة مرور أو رمز أو دعوة.",
   "Activation lets members with active accounts sign in again. Previously ended sessions are not restored.": "يتيح التفعيل لأعضاء الحسابات النشطة تسجيل الدخول مجددًا. لا تُستعاد الجلسات المنتهية سابقًا.",
@@ -348,2 +359,4 @@
   "Account creation needs the live Admin API. No password, token or invitation is generated.": "يتطلب إنشاء الحسابات واجهة الإدارة المباشرة. لا تُنشأ أي كلمة مرور أو رمز أو دعوة.",
+  "Account {name} was created. Hand over the initial password in person or by phone.": "تم إنشاء الحساب {name}. سلّم كلمة المرور الأولية شخصيًا أو عبر الهاتف.",
+  "Account created. Hand over the initial password in person or by phone.": "تم إنشاء الحساب. سلّم كلمة المرور الأولية شخصيًا أو عبر الهاتف.",
   "An account with this email address already exists.": "يوجد حساب بعنوان البريد الإلكتروني هذا بالفعل.",
@@ -351,24 +364,9 @@
   "Choose an organization to see its eligible roles.": "اختر مؤسسة لعرض الأدوار المؤهلة لها.",
+  "Confirm initial password": "تأكيد كلمة المرور الأولية",
+  "Initial password": "كلمة المرور الأولية",
+  "New business account": "حساب أعمال جديد",
+  "Provision business account": "إنشاء حساب أعمال",
+  "The account is created active with the initial password you enter. Hand it to its holder in person or by phone, never by email or chat. BuildPro has no self-service password change; the platform operator can replace a password with the provisioning tool.": "يُنشأ الحساب نشطًا بكلمة المرور الأولية التي تدخلها. سلّمها لصاحبها شخصيًا أو عبر الهاتف، وليس عبر البريد الإلكتروني أو المحادثة. لا يتيح BuildPro تغيير كلمة المرور ذاتيًا؛ ويمكن لمشغّل المنصة استبدال كلمة المرور بأداة التزويد.",
+  "The initial password does not meet the credential policy.": "لا تستوفي كلمة المرور الأولية سياسة بيانات الاعتماد.",
+  "The two passwords do not match.": "كلمتا المرور غير متطابقتين.",
 }
````
