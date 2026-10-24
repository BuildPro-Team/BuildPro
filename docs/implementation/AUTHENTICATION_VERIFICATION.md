# Issue #11 authentication implementation and verification

Backend ADR-007 implementation on `codex/11-authentication-implementation`, based on merged PR #14 / main `8347e4fff4841355a16992d9ea34533b7464bd1f`. Explicit implementation assignment followed documentation approval on 2026-10-24. Human review/CI remain independent gates. [Approved contract](../architecture/AUTHENTICATION_SESSION_CONTRACT.md), [technical schema](../design/AUTHENTICATION_SESSION_SCHEMA.md), [plan](../ai/plans/11-authentication.md).

## Implemented boundary

- Five `/api/v1` endpoints: GET `auth/csrf`, POST `auth/login`, POST `auth/mobile/login`, POST `auth/logout`, GET `me`. Development OpenAPI describes the DTOs/errors; health remains anonymous and database diagnostics stay Development-only.
- API owns transport, HTTPS enforcement, strict JSON/body limits, sanitized ProblemDetails, antiforgery and a server-derived principal. Application owns login/password verification, bounded shared quotas, credential/policy rules and store/clock interfaces. Infrastructure owns PostgreSQL locks, sessions and atomic Identity revocation. Domain and both client applications are unchanged.
- Default authentication is required for new endpoints. Resource owners must add role AND tenant/Project/resource policies and tests; authentication alone grants no commercial access. Test-only protected probes verify role denial/current organization without adding public business endpoints.
- The migration adds exactly one technical table and no business fields, credential backfill, seeds or startup migration. Existing Identity mutation/savepoint guards remain active; bulk/direct SQL identity writes remain unsupported. Technical tracked-row updates are blocked in favor of guarded session operations.

## Executed environment and safety

The original seven modified files were excluded from a permanent sibling Git worktree. The committed SDK pin was preserved. Host SDK 10.0.112 was incompatible, so an official SHA-512-verified SDK 10.0.402 was used in a task-local directory; repository-local EF 10.0.13 was restored. No global tool or SDK pin was changed.

PostgreSQL 18.6 ran in a newly initialized, owned, mode-0700 private disposable cluster, Unix-socket only with no TCP listener. Database ownership, server version and exact data directory were checked before mutations; names alone were not treated as authorization. Only these disposable databases were used:

- `buildpro_test_auth11`: full PostgreSQL/API suite, fresh migration and test-only cleanup.
- `buildpro_test_auth11_upgrade`: initial → latest migration on an empty baseline.
- `buildpro_test_auth11_upgrade_data`: initial → latest migration with synthetic valid Identity rows. A before/after aggregate row fingerprint confirmed all existing Identity fields/assignments were preserved; the new session table started empty.

No connection strings, real credentials or hashes are recorded here. `buildpro_dev`, shared and production databases were never accessed. No Down migration was executed.

## Verification results

Commands ran from the feature-worktree root using the compatible task-local SDK and explicitly verified test variables. The task-local wrapper supplied only those targets without printing connection values.

| Command/check | Actual result |
| --- | --- |
| `dotnet tool restore`; `dotnet ef --version` | Restored repository-local tool; EF 10.0.13 |
| `dotnet restore backend/BuildPro.slnx` | Passed |
| `dotnet build backend/BuildPro.slnx -c Release --no-restore` | Passed; zero warnings/errors |
| `dotnet test backend/BuildPro.slnx -c Release --no-build` | Passed: 27 unit + 92 API/PostgreSQL integration tests, zero failures/skips |
| `dotnet ef migrations has-pending-model-changes --project backend/src/BuildPro.Infrastructure --startup-project backend/src/BuildPro.Api --configuration Release --no-build` | Passed; no pending changes |
| Fresh apply and initial-baseline → `20261024181141_AuthenticationSessions` upgrade | Passed on the separate disposable targets above, including populated Identity data preservation |
| Mapping / migration / designer / snapshot review | Additive table, four checks, RESTRICT FK and three indexes; existing business migrations unchanged |
| AI structural validator / 17 validator tests / changed local links / `git diff --check` | Passed: 37 managed files / 16 skills; 17 validator tests; 14 changed Markdown files / 93 local paths; whitespace clean |

TRX artifacts remain ignored local test outputs and are not committed. CI results must be read from the implementation PR; local execution is not a CI claim.

## Acceptance evidence

Test sources: [unit policy](../../backend/tests/BuildPro.UnitTests/Authentication/AuthenticationPolicyTests.cs), [unit service](../../backend/tests/BuildPro.UnitTests/Authentication/AuthenticationServiceTests.cs), [HTTP contracts](../../backend/tests/BuildPro.IntegrationTests/Authentication/AuthenticationApiTests.cs), [persistence/lifecycle](../../backend/tests/BuildPro.IntegrationTests/Authentication/SessionPersistenceTests.cs), [concurrency](../../backend/tests/BuildPro.IntegrationTests/Authentication/SessionConcurrencyTests.cs). Existing Domain/password/persistence tests also ran.

| Criteria | Evidence / practical boundary |
| --- | --- |
| AUTH-01 | Both transport flows; current roles/organization returned from persisted users, including multi-role fixtures |
| AUTH-02 | Generic unknown/wrong/inactive/suspended/inactive-organization failures; dummy verification spy; PostgreSQL Unicode/whitespace canonicalization; log redaction |
| AUTH-03 | Canonical CSPRNG secret format, digest-only persisted rows, independent sessions, Web replacement, collision retry, strict carrier rejection, exact host-cookie names (including alias/duplicate rejection) and cookie flags |
| AUTH-04 | Strict idle/absolute equality, configurable defaults, existing per-row policy retained after configuration change; no refresh endpoint |
| AUTH-05 | Read-only `/me`/CSRF validation, interval boundaries, conservative expiry, twelve parallel due requests produce one activity UPDATE; no writes inside interval |
| AUTH-06 | Logout/replay/idempotency, logout versus renewal, unavailable-store 503; no successful-revocation claim on outage |
| AUTH-07 | Password/status/role assignment/removal/org disable and supported reassignment; outer rollback/savepoint failure; login-versus-change, org-disable-versus-user-create and membership lock-wait races; reactivation does not revive |
| AUTH-08 | Fresh primary session/current Identity queries on every protected request; post-commit rejection; unconfigured storage and injected session-read/required-activity-write failures return sanitized 503 without revoking a working credential. Already-authorized in-flight commands still need their own transactional resource check |
| AUTH-09 | Pre-login/post-login/logout token binding, unsafe cookie probe, absent/forged CSRF and cross-origin rejection, mixed/duplicate carrier negatives; native bearer cannot fall back to ambient cookies |
| AUTH-10 | Shared route account/source quotas, rolling windows, concurrency admission/release, bounded partitions without active-quota eviction; spoofed forwarded headers do not change connection-source enforcement |
| AUTH-11 | Principal from current persisted state; supplied actor/tenant/role JSON rejected, own organization returned; Supplier/platform accounts fail buyer-role probes. Procurement Project/resource entities are absent; their feature owners must add real resource authorization tests |
| AUTH-12 | Fresh apply, empty/populated baseline upgrades, retained Identity fingerprint, database constraints and fixture cleanup; final model parity |
| AUTH-13 | Five OpenAPI endpoints with bounded DTOs, no-store/errors, 401/403/503 and Development-only diagnostics; insecure production auth rejected before redirect |

## Configuration and integration handoff

`Authentication` binds `IdleTimeout`, `AbsoluteLifetime`, `ActivityWriteInterval`, `SourceAttempts`, `AccountAttempts`, `ConcurrentLogins` and `MaximumPartitions` to the documented initial defaults. Durations must be positive whole seconds and activity interval < idle <= absolute lifetime. Policy failures stop startup. Existing row deadlines/idle duration are immutable; activity interval remains capped by half each row's idle duration.

`Authentication:DataProtectionKeyPath` optionally selects a persistent restricted key directory; default is `<content-root>/.buildpro/authentication-keys` (ignored). New Unix directories are created with owner-only permissions. Operators must verify existing directory ACLs, persistence/backups and protection at rest; share keys/application discriminator only for deliberately trusted multiple instances. No production key material is committed.

Use a trusted primary connection and same-origin HTTPS Web/API. Forwarded headers are not trusted/configured implicitly; any reverse proxy requires explicit trusted-proxy/TLS/origin configuration. Do not enable HTTP credentials or disable certificate validation. Keep proxy/APM request bodies, Cookie/Set-Cookie/Authorization and raw query strings out of logs; application request-start query logging is suppressed and redaction is tested. This is not a penetration test or proxy instrumentation audit.

React must bootstrap CSRF, send `X-CSRF-TOKEN`, reacquire it on identity changes, and clear private state on 401/logout. Flutter must implement the approved OS-backed storage, trusted HTTPS/no cross-origin redirect forwarding and outage/logout semantics in a separately assigned client slice. No React/Flutter screens or dependencies were changed or tested here.

Before merge, another developer must review migration order against current shared schema work, all security/concurrency paths and required CI. Before authenticated demo, provide approved test accounts and trusted HTTPS/certificates/proxy/key persistence. Before enabling cleanup, decide retention/batch scheduling; expired/revoked rows currently remain but cannot authenticate. Single-process login quotas reset on restart and need shared enforcement review before scaling. Table growth, primary availability, conservative idle expiry and the documented in-flight revocation boundary remain accepted operational trade-offs. No essential backend test/security decision is intentionally deferred.
