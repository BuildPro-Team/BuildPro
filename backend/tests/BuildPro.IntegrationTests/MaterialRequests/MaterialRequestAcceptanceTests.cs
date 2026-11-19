using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BuildPro.Application.MaterialRequests;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Infrastructure.MaterialRequests;
using BuildPro.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.IntegrationTests.MaterialRequests;

// PR #54 review follow-up: F54-01 quantity scale, F54-03 error precedence, HTTP 413, role
// revocation (MR-D02) and deterministic PostgreSQL concurrency. Shares the seeded fixture of
// MaterialRequestApiTests (owner engineer, other member engineer, outsider, procurement member).
public sealed partial class MaterialRequestApiTests
{
    private const int Limit = BuildPro.Api.MaterialRequests.MaterialRequestBodyAttribute.MaximumBytes;

    // ---------------------------------------------------------------- F54-01

    [PostgresFact]
    public async Task Database_quantity_constraint_enforces_exact_scale_and_bounds_without_rounding()
    {
        using var client = await As(_engineer);
        var (id, etag) = await DraftAsync(client);
        var added = await AddAsync(client, id, etag, _cement.Id, "1");
        var itemId = Guid.Parse(added.Body.GetProperty("items")[0].GetProperty("materialRequestItemId").GetString()!);
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        foreach (var accepted in new[] { "1", "1.5", "1.234", "0.001", "1.000", "999999999999999.999" })
        {
            await using var update = new NpgsqlCommand(
                "UPDATE material_request_items SET requested_quantity = $1::numeric WHERE material_request_item_id = $2 RETURNING requested_quantity::text", connection)
            { Parameters = { new() { Value = accepted }, new() { Value = itemId } } };
            Assert.Equal(accepted, (string?)await update.ExecuteScalarAsync());          // stored scale is the written scale
            var detail = await Call(client, Send(HttpMethod.Get, $"/api/v1/material-requests/{id}"));
            Assert.Equal(HttpStatusCode.OK, detail.Status);
            Assert.Equal(accepted, detail.Body.GetProperty("items")[0].GetProperty("requestedQuantity").GetString());
        }

        foreach (var rejected in new[] { "1.0000", "1.2345", "0.0010", "0", "0.000", "-1", "-0.5", "1000000000000000", "1234567890123456.5", "NaN", "Infinity", "-Infinity" })
        {
            await using var update = new NpgsqlCommand(
                "UPDATE material_request_items SET requested_quantity = $1::numeric WHERE material_request_item_id = $2", connection)
            { Parameters = { new() { Value = rejected }, new() { Value = itemId } } };
            var error = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.Equal("ck_material_request_items_quantity", error.ConstraintName);

            await using var insert = new NpgsqlCommand(
                "INSERT INTO material_request_items (material_request_item_id, material_request_id, material_id, requested_quantity, unit, specification) "
                + "VALUES ($1, $2, $3, $4::numeric, 'ton', NULL)", connection)
            { Parameters = { new() { Value = Guid.CreateVersion7() }, new() { Value = Guid.Parse(id) }, new() { Value = _steel.Id }, new() { Value = rejected } } };
            Assert.Equal("ck_material_request_items_quantity", (await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync())).ConstraintName);
        }

        // A full-precision maximum written through the API round-trips exactly.
        var current = await Call(client, Send(HttpMethod.Get, $"/api/v1/material-requests/{id}"));
        var max = await Call(client, Send(HttpMethod.Patch, $"/api/v1/material-request-items/{itemId}", """{"requestedQuantity":"999999999999999.999"}""", current.ETag));
        Assert.Equal(HttpStatusCode.OK, max.Status);
        Assert.Equal("999999999999999.999", max.Body.GetProperty("items")[0].GetProperty("requestedQuantity").GetString());
    }

    // ---------------------------------------------------------------- F54-03

    private static HttpRequestMessage Raw(HttpMethod method, string path, HttpContent? content, string? etag)
    {
        var message = new HttpRequestMessage(method, path) { Content = content };
        if (etag is not null) message.Headers.TryAddWithoutValidation("If-Match", etag);
        return message;
    }

    private static HttpContent Body(string json, string mediaType = "application/json") =>
        new StringContent(json, Encoding.UTF8, mediaType);

    /// <summary>Valid JSON padded with whitespace to an exact byte length.</summary>
    private static ByteArrayContent Padded(string json, int bytes)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(json + new string(' ', bytes - Encoding.UTF8.GetByteCount(json))));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    private sealed record Target(HttpMethod Method, string Path, bool Conditional, string? ValidJson);

    private async Task<(string Id, string ETag, string ItemId, Target[] Targets)> OwnedRequestAsync()
    {
        using var owner = await As(_engineer);
        var (id, etag) = await DraftAsync(owner);
        var added = await AddAsync(owner, id, etag, _cement.Id, "2");
        var itemId = added.Body.GetProperty("items")[0].GetProperty("materialRequestItemId").GetString()!;
        return (id, added.ETag!, itemId, Targets(_project.Id.ToString(), id, itemId));
    }

    private Target[] Targets(string projectId, string requestId, string itemId) =>
    [
        new(HttpMethod.Post, $"/api/v1/projects/{projectId}/material-requests", false, "{}"),
        new(HttpMethod.Patch, $"/api/v1/material-requests/{requestId}", true, """{"requiredDate":null}"""),
        new(HttpMethod.Post, $"/api/v1/material-requests/{requestId}/items", true, JsonSerializer.Serialize(new { materialId = _steel.Id, requestedQuantity = "1" })),
        new(HttpMethod.Patch, $"/api/v1/material-request-items/{itemId}", true, """{"requestedQuantity":"3"}"""),
        new(HttpMethod.Delete, $"/api/v1/material-request-items/{itemId}", true, null),
        new(HttpMethod.Post, $"/api/v1/material-requests/{requestId}/submit", true, null)
    ];

    /// <summary>Every header/body defect a caller could combine with an inaccessible target.</summary>
    private static IEnumerable<HttpRequestMessage> Defects(Target target, string etag)
    {
        yield return Raw(target.Method, target.Path, Body("{"), null);                                   // malformed body, no If-Match
        yield return Raw(target.Method, target.Path, Body("{"), "W/" + etag);                            // malformed body and If-Match
        yield return Raw(target.Method, target.Path, Padded("{}", Limit + 1), etag);                    // oversized
        yield return Raw(target.Method, target.Path, Body("{}", "text/plain"), etag);                    // unsupported media type
        yield return Raw(target.Method, target.Path, Body("""{"requestedQuantity":"0","requiredDate":"2026-02-30"}"""), etag); // invalid fields
        yield return Raw(target.Method, target.Path, target.ValidJson is null ? null : Body(target.ValidJson),
            "\"mr-v1.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"");                                       // stale If-Match, valid body
    }

    [PostgresFact]
    public async Task Out_of_scope_and_nonexistent_targets_are_concealed_before_any_header_or_body_validation()
    {
        var (_, etag, _, targets) = await OwnedRequestAsync();
        var foreignOrg = await _h.OrganizationAsync();
        var foreignEngineer = await _h.UserAsync("Foreign Engineer", [RoleCodes.SiteEngineer], foreignOrg);
        using var outsider = await As(_outsiderEngineer);      // same organization, not a Project member
        using var foreign = await As(foreignEngineer);         // other tenant
        using var owner = await As(_engineer);
        var missing = Targets(Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        var malformedIds = Targets("not-a-guid", "not-a-guid", "not-a-guid");

        var cases = targets.SelectMany(t => new[] { (outsider, t), (foreign, t) })
            .Concat(missing.Select(t => (owner, t))).Concat(malformedIds.Select(t => (owner, t)));
        foreach (var (client, target) in cases)
            foreach (var message in Defects(target, etag))
            {
                var result = await Call(client, message);
                Assert.True(result.Status == HttpStatusCode.NotFound, $"{target.Method} {target.Path} -> {(int)result.Status}");
                Assert.Equal("RESOURCE_NOT_FOUND", Code(result.Body));
                Assert.False(result.Body.TryGetProperty("errors", out _));              // no field-level hints leak
            }
    }

    [PostgresFact]
    public async Task Unauthenticated_and_policy_denied_writes_fail_before_resource_header_and_body_checks()
    {
        var (_, etag, _, targets) = await OwnedRequestAsync();
        var supplierOrg = await _h.OrganizationAsync(OrganizationType.Supplier);
        var supplier = await _h.UserAsync("Supplier", [RoleCodes.Supplier], supplierOrg);
        var admin = await _h.Auth.SeedAsync("mr-precedence-admin@example.test", platform: true);
        using var anonymous = _factory.Client();
        using var manager = await As(null);
        using var procurement = await As(_procurement);
        using var supplierClient = await As(supplier);
        using var adminClient = await As(admin);

        foreach (var target in targets)
        {
            foreach (var message in Defects(target, etag))
                Assert.Equal(HttpStatusCode.Unauthorized, (await Call(anonymous, message)).Status);
            foreach (var client in new[] { manager, procurement, supplierClient, adminClient })
                foreach (var message in Defects(target, etag))
                {
                    var result = await Call(client, message);
                    Assert.True(result.Status == HttpStatusCode.Forbidden, $"{target.Method} {target.Path} -> {(int)result.Status}");
                    Assert.Equal("ACCESS_DENIED", Code(result.Body));
                }
        }
    }

    [PostgresFact]
    public async Task In_scope_non_originator_is_denied_before_header_and_body_validation()
    {
        var (_, etag, _, targets) = await OwnedRequestAsync();
        using var other = await As(_otherEngineer);              // current member Site Engineer, not the originator
        foreach (var target in targets.Where(x => x.Conditional))
            foreach (var message in Defects(target, etag))
            {
                var result = await Call(other, message);
                Assert.True(result.Status == HttpStatusCode.Forbidden, $"{target.Method} {target.Path} -> {(int)result.Status}");
                Assert.Equal("ACCESS_DENIED", Code(result.Body));
                Assert.False(result.Body.TryGetProperty("errors", out _));
            }
        // The same member may still create a request of their own in this Project.
        Assert.Equal(HttpStatusCode.Created, (await Call(other, Send(HttpMethod.Post, RequestsPath, "{}"))).Status);
    }

    [PostgresFact]
    public async Task Originator_errors_follow_the_documented_precedence()
    {
        using var owner = await As(_engineer);
        var (id, created) = await DraftAsync(owner);
        var added = await AddAsync(owner, id, created, _cement.Id, "2");
        var current = added.ETag!;
        var stale = created;
        var items = $"/api/v1/material-requests/{id}/items";
        var itemId = added.Body.GetProperty("items")[0].GetProperty("materialRequestItemId").GetString()!;
        var steel = JsonSerializer.Serialize(new { materialId = _steel.Id, requestedQuantity = "1" });

        async Task Expect(HttpRequestMessage message, int status, string code, string? field = null)
        {
            var result = await Call(owner, message);
            Assert.True((int)result.Status == status, $"{message.Method} {message.RequestUri} expected {status}, got {(int)result.Status}");
            Assert.Equal(code, Code(result.Body));
            if (field is not null) Assert.True(result.Body.GetProperty("errors").TryGetProperty(field, out _), field);
        }

        // 428/400 If-Match before any body defect.
        await Expect(Raw(HttpMethod.Post, items, Body("{"), null), 428, "MATERIAL_REQUEST_PRECONDITION_REQUIRED");
        await Expect(Raw(HttpMethod.Post, items, Padded("{}", Limit + 1), null), 428, "MATERIAL_REQUEST_PRECONDITION_REQUIRED");
        await Expect(Raw(HttpMethod.Post, items, Body("{}", "text/plain"), null), 428, "MATERIAL_REQUEST_PRECONDITION_REQUIRED");
        await Expect(Raw(HttpMethod.Post, items, Body("{"), "W/" + current), 400, "MATERIAL_REQUEST_INVALID_REQUEST", "If-Match");
        await Expect(Raw(HttpMethod.Delete, $"/api/v1/material-request-items/{itemId}", Body("{}"), null), 428, "MATERIAL_REQUEST_PRECONDITION_REQUIRED");
        // 400/413/415 body before field validation and before the stale comparison.
        await Expect(Raw(HttpMethod.Post, items, Body("{"), stale), 400, "MATERIAL_REQUEST_INVALID_REQUEST");
        await Expect(Raw(HttpMethod.Post, items, Padded(steel, Limit + 1), stale), 413, "MATERIAL_REQUEST_PAYLOAD_TOO_LARGE");
        await Expect(Raw(HttpMethod.Post, items, Body(steel, "text/plain"), stale), 415, "MATERIAL_REQUEST_UNSUPPORTED_MEDIA_TYPE");
        await Expect(Raw(HttpMethod.Delete, $"/api/v1/material-request-items/{itemId}", Body("{}"), stale), 400, "MATERIAL_REQUEST_INVALID_REQUEST");
        // 422 field (including the Catalog existence check) before 412 stale.
        await Expect(Raw(HttpMethod.Post, items, Body(JsonSerializer.Serialize(new { materialId = _steel.Id, requestedQuantity = "1.0000" })), stale),
            422, "MATERIAL_REQUEST_VALIDATION_FAILED", "requestedQuantity");
        await Expect(Raw(HttpMethod.Post, items, Body(JsonSerializer.Serialize(new { materialId = Guid.NewGuid(), requestedQuantity = "1" })), stale),
            422, "MATERIAL_REQUEST_VALIDATION_FAILED", "materialId");
        // 412 stale before 409 duplicate.
        await Expect(Raw(HttpMethod.Post, items, Body(JsonSerializer.Serialize(new { materialId = _cement.Id, requestedQuantity = "1" })), stale),
            412, "MATERIAL_REQUEST_VERSION_CONFLICT");
        await Expect(Raw(HttpMethod.Post, items, Body(JsonSerializer.Serialize(new { materialId = _cement.Id, requestedQuantity = "1" })), current),
            409, "MATERIAL_REQUEST_ITEM_EXISTS", "materialId");

        // 412 stale before 409 state, and 409 state before the 422 empty-submit rule.
        var submitted = await Call(owner, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", etag: current));
        Assert.Equal(HttpStatusCode.OK, submitted.Status);
        await Expect(Raw(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", null, current), 412, "MATERIAL_REQUEST_VERSION_CONFLICT");
        await Expect(Raw(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", null, submitted.ETag), 409, "MATERIAL_REQUEST_INVALID_TRANSITION");
        var (emptyId, emptyTag) = await DraftAsync(owner);
        await Expect(Raw(HttpMethod.Post, $"/api/v1/material-requests/{emptyId}/submit", null, emptyTag), 422, "MATERIAL_REQUEST_EMPTY");

        // A COMPLETED Project: a stale tag is still 412; the current tag reaches the 409 state rule.
        await using (var db = fixture.CreateContext())
        {
            var project = await db.Projects.SingleAsync(x => x.Id == _project.Id);
            project.Complete();
            await db.SaveChangesAsync();
        }
        await Expect(Raw(HttpMethod.Post, $"/api/v1/material-requests/{emptyId}/items", Body(steel), created), 412, "MATERIAL_REQUEST_VERSION_CONFLICT");
        await Expect(Raw(HttpMethod.Post, $"/api/v1/material-requests/{emptyId}/items", Body(steel), emptyTag), 409, "MATERIAL_REQUEST_INVALID_TRANSITION");
        await Expect(Raw(HttpMethod.Post, RequestsPath, Body("{}"), null), 409, "MATERIAL_REQUEST_INVALID_TRANSITION");
    }

    // ---------------------------------------------------------------- HTTP 413

    /// <summary>Non-seekable, length-unknown source (sent chunked) that counts what the server pulls.</summary>
    private sealed class EndlessJsonStream(long total) : Stream
    {
        private long _position;
        public long Consumed => Interlocked.Read(ref _position);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = total - _position;
            if (remaining <= 0) return 0;
            var n = (int)Math.Min(count, remaining);
            for (var i = 0; i < n; i++) buffer[offset + i] = _position + i == 0 ? (byte)'{' : (byte)' ';
            Interlocked.Add(ref _position, n);
            return n;
        }
    }

    [PostgresFact]
    public async Task Payload_limit_is_enforced_for_declared_and_streamed_bodies_without_unbounded_buffering()
    {
        using var owner = await As(_engineer);
        // Exactly at the limit is accepted; one byte over is rejected from Content-Length alone.
        Assert.Equal(HttpStatusCode.Created, (await Call(owner, Raw(HttpMethod.Post, RequestsPath, Padded("{}", Limit), null))).Status);
        var declared = await Call(owner, Raw(HttpMethod.Post, RequestsPath, Padded("{}", Limit + 1), null));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, declared.Status);
        Assert.Equal("MATERIAL_REQUEST_PAYLOAD_TOO_LARGE", Code(declared.Body));

        var (id, etag) = await DraftAsync(owner);
        foreach (var (method, path, tag) in new[] { (HttpMethod.Post, RequestsPath, (string?)null), (HttpMethod.Post, $"/api/v1/material-requests/{id}/items", etag) })
        {
            var source = new EndlessJsonStream(64L * 1024 * 1024);
            var content = new StreamContent(source);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            Assert.Null(content.Headers.ContentLength);                                  // no Content-Length: streamed
            var streamed = await Call(owner, Raw(method, path, content, tag));
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, streamed.Status);
            Assert.Equal("MATERIAL_REQUEST_PAYLOAD_TOO_LARGE", Code(streamed.Body));
            Assert.True(source.Consumed < 1024 * 1024, $"server pulled {source.Consumed} bytes of a 64 MiB body");
        }
    }

    // ---------------------------------------------------------------- MR-D02 role revocation

    private async Task RevokeAsync(Guid userId, string role)
    {
        await using var db = fixture.CreateContext();
        var user = await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == userId);
        user.RemoveRole(user.Roles.Single(x => x.Role.Code == role).RoleId);
        await db.SaveChangesAsync();
    }

    private async Task JoinAsync(Guid userId)
    {
        await using var db = fixture.CreateContext();
        var project = await db.Projects.Include(x => x.Members).SingleAsync(x => x.Id == _project.Id);
        project.AddMember(await db.Users.Include(x => x.Roles).ThenInclude(x => x.Role).SingleAsync(x => x.Id == userId), TimeProvider.System);
        await db.SaveChangesAsync();
    }

    [PostgresFact]
    public async Task Role_revocation_takes_effect_at_the_time_of_action_while_membership_is_unchanged()
    {
        // A dual-role member keeps Procurement read access after losing SITE_ENGINEER: reads stay 200, writes become 403.
        var dual = await _h.UserAsync("Dual Role Member", [RoleCodes.SiteEngineer, RoleCodes.ProcurementOfficer]);
        await JoinAsync(dual.Id);
        using var client = await As(dual);
        var (id, etag) = await DraftAsync(client);
        var added = await AddAsync(client, id, etag, _cement.Id, "1");
        Assert.Equal(HttpStatusCode.Created, added.Status);
        Assert.True(RequestedQuantity.TryParse("4", out var four));
        var store = new PostgresMaterialRequestStore(_h.Auth.Factory, TimeProvider.System);
        var staleClaims = new MaterialRequestActor(dual.Id, _h.Organization.Id);      // as if the role claim were still cached

        await RevokeAsync(dual.Id, RoleCodes.SiteEngineer);
        await using (var db = fixture.CreateContext())
            Assert.True(await db.ProjectMembers.AnyAsync(x => x.ProjectId == _project.Id && x.UserId == dual.Id));   // membership untouched

        // A role change revokes every existing session of the user (identity session invalidation).
        var revoked = await AddAsync(client, id, added.ETag!, _steel.Id, "1");
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.Status);
        Assert.Equal("AUTH_REQUIRED", Code(revoked.Body));
        // A new session carries only the remaining role: writes are denied by policy, reads continue.
        using var fresh = await As(dual);
        var write = await AddAsync(fresh, id, added.ETag!, _steel.Id, "1");
        Assert.Equal(HttpStatusCode.Forbidden, write.Status);
        Assert.Equal("ACCESS_DENIED", Code(write.Body));
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(fresh, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", etag: added.ETag))).Status);
        Assert.Equal(HttpStatusCode.OK, (await Call(fresh, Send(HttpMethod.Get, $"/api/v1/material-requests/{id}"))).Status);
        // The persistence layer independently re-establishes the role under its locks.
        Assert.Equal(MaterialRequestErrorKind.Forbidden, (await store.AuthorizeWriteAsync(staleClaims, new(null, Guid.Parse(id), null), default))!.Kind);
        Assert.Equal(MaterialRequestErrorKind.Forbidden, (await store.AddItemAsync(staleClaims, Guid.Parse(id), added.ETag!.Trim('"'), new(_steel.Id, four, null), default)).Error!.Kind);

        // A Site-Engineer-only member who loses the role loses read access as well; the store conceals the request.
        using var owner = await As(_engineer);
        var (ownedId, ownedTag) = await DraftAsync(owner);
        await RevokeAsync(_engineer.Id, RoleCodes.SiteEngineer);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Call(owner, Send(HttpMethod.Get, $"/api/v1/material-requests/{ownedId}"))).Status);
        using var roleless = await As(_engineer);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(roleless, Send(HttpMethod.Get, $"/api/v1/material-requests/{ownedId}"))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await AddAsync(roleless, ownedId, ownedTag, _steel.Id, "1")).Status);
        Assert.Equal(MaterialRequestErrorKind.NotFound, (await store.SubmitAsync(new(_engineer.Id, _h.Organization.Id), Guid.Parse(ownedId), ownedTag.Trim('"'), default)).Error!.Kind);

        await using var check = fixture.CreateContext();
        Assert.Single(await check.MaterialRequestItems.Where(x => x.MaterialRequestId == Guid.Parse(id)).ToListAsync());   // nothing was written
        Assert.Equal(MaterialRequestStatus.Draft, (await check.MaterialRequests.SingleAsync(x => x.Id == Guid.Parse(ownedId))).Status);
    }

    // ---------------------------------------------------------------- Concurrency (deterministic)

    /// <summary>Opens a separate connection and transaction that takes and holds a row lock.</summary>
    private async Task<(NpgsqlConnection Connection, NpgsqlTransaction Transaction)> HoldAsync(string sql, params object[] values)
    {
        var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await ExecuteAsync(connection, transaction, sql, values);
        return (connection, transaction);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value });
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Waits (by observing pg_stat_activity, not by timing) until N other backends are blocked on a lock.</summary>
    private async Task WaitForLockWaitersAsync(int count)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        for (var attempt = 0; attempt < 600; attempt++)
        {
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND pid <> pg_backend_pid()", connection);
            if ((long)(await command.ExecuteScalarAsync())! >= count) return;
            await Task.Delay(25);
        }
        throw new TimeoutException($"Expected {count} blocked backend(s).");
    }

    [PostgresFact]
    public async Task Concurrent_submit_and_edit_with_the_same_revision_serialize_to_exactly_one_winner()
    {
        using var owner = await As(_engineer);
        var (id, created) = await DraftAsync(owner);
        var tag = (await AddAsync(owner, id, created, _cement.Id, "1")).ETag!;
        var (connection, transaction) = await HoldAsync("SELECT 1 FROM material_requests WHERE material_request_id = $1 FOR UPDATE", Guid.Parse(id));
        Task<(HttpStatusCode Status, JsonElement Body, string? ETag)> submit, edit;
        await using (connection)
        {
            submit = Call(owner, Send(HttpMethod.Post, $"/api/v1/material-requests/{id}/submit", etag: tag));
            edit = AddAsync(owner, id, tag, _steel.Id, "2");
            await WaitForLockWaitersAsync(2);                                   // both commands are queued on the request row
            await transaction.CommitAsync();
        }
        var (s, e) = (await submit, await edit);
        var submitWon = s.Status == HttpStatusCode.OK;
        Assert.True(submitWon ^ (e.Status == HttpStatusCode.Created), $"submit={(int)s.Status} edit={(int)e.Status}");
        var loser = submitWon ? e : s;
        Assert.Equal(HttpStatusCode.PreconditionFailed, loser.Status);
        Assert.Equal("MATERIAL_REQUEST_VERSION_CONFLICT", Code(loser.Body));

        await using var db = fixture.CreateContext();
        var request = await db.MaterialRequests.Include(x => x.Items).SingleAsync(x => x.Id == Guid.Parse(id));
        Assert.Equal(submitWon ? MaterialRequestStatus.PendingApproval : MaterialRequestStatus.Draft, request.Status);
        Assert.Equal(submitWon ? 1 : 2, request.Items.Count);                    // never a line added to a submitted request
        Assert.Equal((submitWon ? s : e).ETag, (await Call(owner, Send(HttpMethod.Get, $"/api/v1/material-requests/{id}"))).ETag);
    }

    [PostgresFact]
    public async Task Concurrent_duplicate_material_additions_leave_exactly_one_line()
    {
        using var owner = await As(_engineer);
        var (id, tag) = await DraftAsync(owner);
        var (connection, transaction) = await HoldAsync("SELECT 1 FROM material_requests WHERE material_request_id = $1 FOR UPDATE", Guid.Parse(id));
        Task<(HttpStatusCode Status, JsonElement Body, string? ETag)> first, second;
        await using (connection)
        {
            first = AddAsync(owner, id, tag, _steel.Id, "1");
            second = AddAsync(owner, id, tag, _steel.Id, "2");
            await WaitForLockWaitersAsync(2);
            await transaction.CommitAsync();
        }
        var statuses = new[] { (await first).Status, (await second).Status }.Order().ToArray();
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.PreconditionFailed], statuses);

        // Below the API, the unique index is the last line of defence for writers that bypass the request lock.
        var (blocker, blockerTransaction) = await HoldAsync(
            "INSERT INTO material_request_items (material_request_item_id, material_request_id, material_id, requested_quantity, unit) VALUES ($1, $2, $3, 1, 'bag')",
            Guid.CreateVersion7(), Guid.Parse(id), _cement.Id);
        await using var racer = new NpgsqlConnection(fixture.ConnectionString);
        await racer.OpenAsync();
        Task racing;
        await using (blocker)
        {
            racing = ExecuteAsync(racer, null,
                "INSERT INTO material_request_items (material_request_item_id, material_request_id, material_id, requested_quantity, unit) VALUES ($1, $2, $3, 2, 'bag')",
                Guid.CreateVersion7(), Guid.Parse(id), _cement.Id);
            await WaitForLockWaitersAsync(1);                                   // second insert waits on the uncommitted unique key
            await blockerTransaction.CommitAsync();
        }
        var violation = await Assert.ThrowsAsync<PostgresException>(() => racing);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, violation.SqlState);
        Assert.Equal("ux_material_request_items_request_material", violation.ConstraintName);

        await using var db = fixture.CreateContext();
        Assert.Equal(1, await db.MaterialRequestItems.CountAsync(x => x.MaterialRequestId == Guid.Parse(id) && x.MaterialId == _steel.Id));
        Assert.Equal(1, await db.MaterialRequestItems.CountAsync(x => x.MaterialRequestId == Guid.Parse(id) && x.MaterialId == _cement.Id));
    }

    [PostgresFact]
    public async Task Line_insertion_and_catalog_mutation_of_the_same_material_serialize_in_both_orders()
    {
        using var owner = await As(_engineer);

        // (1) Catalog change in flight first: the line waits, then snapshots the committed unit (never a stale one).
        var (id, tag) = await DraftAsync(owner);
        var (catalog, catalogTransaction) = await HoldAsync("SELECT 1 FROM materials WHERE material_id = $1 FOR UPDATE", _steel.Id);
        await ExecuteAsync(catalog, catalogTransaction, "UPDATE materials SET default_unit = 'tonne' WHERE material_id = $1", _steel.Id);
        Task<(HttpStatusCode Status, JsonElement Body, string? ETag)> add;
        await using (catalog)
        {
            add = AddAsync(owner, id, tag, _steel.Id, "1");
            await WaitForLockWaitersAsync(1);
            await catalogTransaction.CommitAsync();
        }
        var line = await add;
        Assert.Equal(HttpStatusCode.Created, line.Status);
        Assert.Equal("tonne", line.Body.GetProperty("items")[0].GetProperty("unit").GetString());

        // (2) Reference insertion in flight first: the Catalog rename waits on the key-share lock and then
        // observes the committed reference, so the referenced Material's semantics stay immutable.
        var (otherId, _) = await DraftAsync(owner);
        var officer = await _h.UserAsync("Catalog Officer", [RoleCodes.ProcurementOfficer]);
        using var catalogClient = await As(officer);
        using var material = await catalogClient.GetAsync($"/api/v1/materials/{_cement.Id}");
        var materialTag = material.Headers.ETag!.ToString();
        var (reference, referenceTransaction) = await HoldAsync(
            "INSERT INTO material_request_items (material_request_item_id, material_request_id, material_id, requested_quantity, unit) VALUES ($1, $2, $3, 1, 'bag')",
            Guid.CreateVersion7(), Guid.Parse(otherId), _cement.Id);
        Task<HttpResponseMessage> rename;
        await using (reference)
        {
            var message = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/materials/{_cement.Id}") { Content = Json("""{"name":"Renamed cement"}""") };
            message.Headers.TryAddWithoutValidation("If-Match", materialTag);
            rename = catalogClient.SendAsync(message);
            await WaitForLockWaitersAsync(1);
            await referenceTransaction.CommitAsync();
        }
        using var renamed = await rename;
        Assert.Equal(HttpStatusCode.Conflict, renamed.StatusCode);
        Assert.Equal("MATERIAL_REFERENCED_IMMUTABLE", JsonDocument.Parse(await renamed.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString());
        await using var db = fixture.CreateContext();
        Assert.Equal("Portland cement", (await db.Materials.SingleAsync(x => x.Id == _cement.Id)).Name);
    }
}
