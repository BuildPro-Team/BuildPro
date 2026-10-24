# Issue #11 — Authentication implementation plan

**Owner:** `alaa452` (GitHub assignee / Authentication feature owner). **Decision:** ADR-007 ACCEPTED 2026-10-24 by explicit project-requester approval; PR #14 merged as `8347e4f`. **Implementation:** explicitly assigned on 2026-10-24; implemented on `codex/11-authentication-implementation`; verification and review handoff below. [Issue #11](https://github.com/BuildPro-Team/BuildPro/issues/11) stays open until implemented and verified. The seven unrelated original-checkout modifications are excluded.

## Scope and inspected baseline

Inspected pre-authentication code baseline `fb85d4c91334f6b0d433b6e7870e82be06fd911f`; implementation branch starts at merged PR #14 / `8347e4f`: layered .NET 10 projects; four Identity tables and initial migration; IdentityV3 hash service; canonical PostgreSQL email rules; sorted-user/READ COMMITTED/savepoint guards; public health/Development diagnostics; React and Flutter health shells. At that baseline no login/session/auth middleware existed. Backend authentication is now implemented; client authentication UI/storage remains outside this slice. See [authority](../SOURCE_OF_TRUTH.md), [approved session contract](../../architecture/AUTHENTICATION_SESSION_CONTRACT.md), [technical schema](../../design/AUTHENTICATION_SESSION_SCHEMA.md) and [workflow](../DEVELOPMENT_WORKFLOW.md).

Deliver backend login, current-session logout, `/me`, browser CSRF bootstrap, opaque-session validation/revocation and documented Web/Mobile transport. Support existing roles without inventing procurement permissions. Client UI, secure-storage package installation, provisioning/recovery/MFA/admin endpoints, refresh tokens, audit tables, offline behavior and Catalog CRUD are excluded unless assigned separately. API compatibility tests for both transports are included.

## Ownership and implementation sequence

1. **Readiness — complete for backend work:** PR #14 merged, implementation explicitly assigned, main verified. Permanent sibling worktree preserves the seven original modifications. Compatible task-local SDK and repository-local EF restored without changing pins/global tools. Disposable PostgreSQL ownership/isolation and synthetic accounts verified. Demo HTTPS and human reviewer remain handoff gates.
2. **Reserve shared changes:** Authentication owner controls Program.cs, Identity Application contracts, Infrastructure DI/identity persistence, DbContext/migration/snapshot and auth DTOs for this slice. One migration follows the only baseline on verified main; no competing open migration PR was found at preflight. Authentication owns `20261024181141_AuthenticationSessions`; another developer must confirm shared migration order against any subsequent Catalog work before merge. Reviewer identity remains pending. API client/routing/manifests/CI changes need explicit client scope and coordination; they are not implicitly included.
3. **Application/Domain:** explicit login/logout/current-actor/session-store interfaces, cancellation, errors and fakeable clock; reuse password hash and controlled Identity operations. Keep Domain free of EF/HTTP. No new procurement aggregate.
4. **Infrastructure/schema:** implement the one technical table/configuration/migration/designer/snapshot; canonical email lookup; credential generation/digest validation; primary reads; conditional throttled activity writes; shared lock order and atomic identity-change revocation. Ensure existing SaveChanges/Domain mutation paths participate, rollback/savepoints work and test cleanup includes new FK.
5. **API:** thin Web/Mobile login routes, logout, `/me`, CSRF bootstrap; transport-bound handler, current principal, explicit authentication/authorization middleware order, antiforgery, limits and sanitized ProblemDetails/OpenAPI. Keep general health public and diagnostics/OpenAPI Development-only; reject unsafe fallback/mixed credentials.
6. **Tests and review:** unit + API + real PostgreSQL acceptance matrix below; security/API/migration review before integration. Compare approved contract with both existing clients; no temporary unprotected business endpoints. Record exact command results/skips, not just overall test exit.
7. **Documentation/handoff:** only after implementation evidence update implemented claims and API conventions/OpenAPI; self-review task-only diff, relevant CI and other-developer review. This explicitly assigned implementation follows feature commits/push/PR workflow; Codex never merges or pushes to main.

## Acceptance criteria and evidence map

AUTH-01–AUTH-13 are implemented for the approved backend scope. Executed evidence and exact limits are recorded in the [verification report](../../implementation/AUTHENTICATION_VERIFICATION.md); documentation approval alone was never treated as runtime evidence. AUTH-11 covers the server-derived principal/current organization and test-only authorization probes; procurement resource policies/tests belong to their not-yet-implemented modules.

| ID | Acceptance criterion | Required evidence |
| --- | --- | --- |
| AUTH-01 | Active eligible users log in through each transport; correct multiple roles/current organization | Application + HTTP tests with PostgreSQL persisted users |
| AUTH-02 | Unknown/wrong credentials, inactive/suspended user and inactive organization receive generic 401; no secret/status leak | Negative/dummy-hash/redaction tests; canonical Unicode/whitespace lookup parity |
| AUTH-03 | Fresh 256-bit secret, digest-only storage, correct Web cookie/Mobile body/carrier; no fixation or mixed-transport fallback | Unit + HTTP + persisted-row checks, duplicate/invalid credential parsing |
| AUTH-04 | 30-minute idle/8-hour absolute configurable defaults, per-row policy snapshot, strict equality expiry; no refresh | Fake-clock boundaries/config validation and restart/config-change tests |
| AUTH-05 | 60-second configurable activity throttle; non-renewing `/me`/CSRF/background polling; conservative early expiry only | No-write-under-interval tests, persisted deadline tests, SQL write counts and parallel touches |
| AUTH-06 | Logout invalidates credential after commit, repeat/unknown logout 204 subject to CSRF/transport checks | API and concurrent logout/touch tests; store outage returns 503 |
| AUTH-07 | Password/role/status/org changes revoke affected sessions atomically across supported persistence paths; reactivation cannot revive them | PostgreSQL commit/rollback/savepoint, login/change and org-disable/user-create races, lock-order checks |
| AUTH-08 | Fresh primary validation checks current state every protected request; no positive cache/replica fallback; in-flight boundary documented | API + independent-connection post-commit tests, database read/write failure tests |
| AUTH-09 | Browser CSRF covers login/logout/unsafe cookie operations, identity rebinding, exact origins and cookies; Mobile no cookie fallback | Missing/forged token, Origin, anonymous/post-login bootstrap, transport confusion tests |
| AUTH-10 | Shared route limits enforce IP/account windows, concurrent-work/partition bounds, generic 429/Retry-After and trusted proxies | Deterministic limiter/window/unknown-account/route-switch tests |
| AUTH-11 | Principal is server-derived; role AND resource scope, no admin/null-org tenant access or Supplier Project grant | Principal/tenant-spoofing and test-only protected-route negatives; feature owners add resource tests when entities exist |
| AUTH-12 | Additive schema/constraints/FK/indexes, clean apply and prior-baseline upgrade, snapshot parity, test cleanup | Separate verified disposable PostgreSQL 18 targets; isolated migration/integration evidence |
| AUTH-13 | OpenAPI and error/DTO contract match Web/Mobile, no-store responses, 401/403/503 behavior; relevant checks pass | Contract/API tests, client compatibility review, exact executed check report |

## Verification commands and gates

Use [engineering commands](../ENGINEERING_STANDARDS.md). Executed backend sequence: `dotnet restore backend/BuildPro.slnx`, `dotnet build backend/BuildPro.slnx -c Release --no-restore`, `dotnet test backend/BuildPro.slnx -c Release --no-build`. Restore the repository-local EF tool, verify clean apply/upgrade and `has-pending-model-changes` only against explicitly selected owned disposable PostgreSQL 18 targets. Fixtures migrate/truncate; never inherit unknown connection targets or touch buildpro_dev. Persistence skips are not a pass.

Documentation checks: AI validator, validator tests, changed Markdown links and `git diff --check`. Backend build/unit/API/PostgreSQL and migration tests were executed for this implementation; exact results are linked above. No Web/Mobile code changed and no client/device check is claimed. If a later authorized client slice changes Web/Mobile, run npm check / Flutter analyze+test and separate device/TLS/secure-storage tests; API transport tests alone do not prove device storage works.

## Rollback and remaining prerequisites

Documentation can be corrected through reviewed commits; do not silently reverse an accepted policy. Later code/config rollback must invalidate/stop accepting the abandoned scheme; prefer data-preserving forward fixes and retain additive table unless a destructive rollback is explicitly reviewed. Re-authentication may be required. No automatic startup migration/seeding or Down execution.

Resolved backend prerequisites: documentation integration, assignment, compatible task-local .NET/EF, isolated owned PostgreSQL 18 targets and synthetic fixture accounts. Before merge: required CI, human security/concurrency review and reconfirmed shared migration order. No SDK/client pin was silently altered. Before authenticated demo, verify trusted HTTPS/proxy/certificates. Before client UI, explicitly assign screens and approve the secure-storage dependency/version. Before session cleanup, settle retention/scheduling. SEC-01 and broader SEC-04/05/06/08/12 remain open only for their affected admin/resource operations.

## Progress / evidence

- 2026-10-24: requester approved ADR-007 direction and one technical table; authorized documentation-only branch/commit/push/PR and Issue plan/criteria update. That earlier documentation-only task prohibited code/database changes; the subsequent explicit Issue #11 assignment superseded that restriction for approved backend work and verified disposable databases only.
- 2026-10-24: inspected Issue/body/comments, root/project skills, architecture/security/API/model documents, Identity persistence and test fixture; documentation finalized in the dedicated feature checkout. Verification/publication evidence is reported in the documentation PR; all AUTH implementation criteria were pending at that documentation milestone.

- 2026-10-24: PR #14 merged into main `8347e4f`; explicit backend implementation assignment received. Implemented opaque sessions, five endpoints, CSRF/carrier rules, shared rate limits, guarded activity renewal and atomic Identity invalidation with one additive migration.
- 2026-10-24: real PostgreSQL lifecycle/concurrency/upgrade and HTTP/security tests executed using only owned disposable targets; original dirty checkout preserved. See the [verification report](../../implementation/AUTHENTICATION_VERIFICATION.md) for final counts and operational/human-review boundaries.
