# Issue #11 — Authentication implementation plan

**Owner:** `alaa452` (GitHub assignee / Authentication feature owner). **Decision:** ADR-007 ACCEPTED 2026-10-24 by explicit project-requester approval. **Implementation:** pending; current authorization is documentation, Issue update and documentation PR only. [Issue #11](https://github.com/BuildPro-Team/BuildPro/issues/11) stays open until implemented and verified.

## Scope and inspected baseline

Baseline `fb85d4c91334f6b0d433b6e7870e82be06fd911f`: layered .NET 10 projects; four Identity tables and initial migration; IdentityV3 hash service; canonical PostgreSQL email rules; sorted-user/READ COMMITTED/savepoint guards; public health/Development diagnostics; React and Flutter health shells. No login, session, auth middleware or client authentication currently exists. See [authority](../SOURCE_OF_TRUTH.md), [approved session contract](../../architecture/AUTHENTICATION_SESSION_CONTRACT.md), [technical schema](../../design/AUTHENTICATION_SESSION_SCHEMA.md) and [workflow](../DEVELOPMENT_WORKFLOW.md).

Deliver backend login, current-session logout, `/me`, browser CSRF bootstrap, opaque-session validation/revocation and documented Web/Mobile transport. Support existing roles without inventing procurement permissions. Client UI, secure-storage package installation, provisioning/recovery/MFA/admin endpoints, refresh tokens, audit tables, offline behavior and Catalog CRUD are excluded unless assigned separately. API compatibility tests for both transports are included.

## Ownership and implementation sequence

1. **Readiness:** review/integrate documentation PR through a human; obtain explicit implementation authorization. Reconcile SDK pins with installed tooling independently of the seven existing unrelated working-tree edits. Owner confirms reviewer, HTTPS arrangement, test-account provisioning and disposable DB ownership/isolation. Do not import unrelated edits.
2. **Reserve shared changes:** Authentication owner controls Program.cs, Identity Application contracts, Infrastructure DI/identity persistence, DbContext/migration/snapshot and auth DTOs for this slice. Confirm Catalog developer's migration order before generation; actual other-developer reviewer identity is pending. API client/routing/manifests/CI changes need explicit client scope and coordination; they are not implicitly included.
3. **Application/Domain:** explicit login/logout/current-actor/session-store interfaces, cancellation, errors and fakeable clock; reuse password hash and controlled Identity operations. Keep Domain free of EF/HTTP. No new procurement aggregate.
4. **Infrastructure/schema:** implement the one technical table/configuration/migration/designer/snapshot; canonical email lookup; credential generation/digest validation; primary reads; conditional throttled activity writes; shared lock order and atomic identity-change revocation. Ensure existing SaveChanges/Domain mutation paths participate, rollback/savepoints work and test cleanup includes new FK.
5. **API:** thin Web/Mobile login routes, logout, `/me`, CSRF bootstrap; transport-bound handler, current principal, explicit authentication/authorization middleware order, antiforgery, limits and sanitized ProblemDetails/OpenAPI. Keep general health public and diagnostics/OpenAPI Development-only; reject unsafe fallback/mixed credentials.
6. **Tests and review:** unit + API + real PostgreSQL acceptance matrix below; security/API/migration review before integration. Compare approved contract with both existing clients; no temporary unprotected business endpoints. Record exact command results/skips, not just overall test exit.
7. **Documentation/handoff:** only after implementation evidence update implemented claims and API conventions/OpenAPI; self-review task-only diff, relevant CI and other-developer review. Future authorized implementation follows feature commits/push/PR workflow; Codex never merges or pushes to main.

## Acceptance criteria and evidence map

All implementation criteria are pending. Documentation approval is not runtime evidence.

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

Use [engineering commands](../ENGINEERING_STANDARDS.md). Future backend sequence: `dotnet restore backend/BuildPro.slnx`, `dotnet build backend/BuildPro.slnx -c Release --no-restore`, `dotnet test backend/BuildPro.slnx -c Release --no-build`. Restore the repository-local EF tool, verify clean apply/upgrade and `has-pending-model-changes` only against explicitly selected owned disposable PostgreSQL 18 targets. Fixtures migrate/truncate; never inherit unknown connection targets or touch buildpro_dev. Persistence skips are not a pass.

Documentation-only checks: AI validator, validator tests, changed Markdown links and `git diff --check`. No backend/client build, migration or database test is necessary for this PR; none is claimed. If a later authorized client slice changes Web/Mobile, run npm check / Flutter analyze+test and separate device/TLS/secure-storage tests; API transport tests alone do not prove device storage works.

## Rollback and remaining prerequisites

Documentation can be corrected through reviewed commits; do not silently reverse an accepted policy. Later code/config rollback must invalidate/stop accepting the abandoned scheme; prefer data-preserving forward fixes and retain additive table unless a destructive rollback is explicitly reviewed. Re-authentication may be required. No automatic startup migration/seeding or Down execution.

Pending implementation prerequisites: human documentation review/integration; explicit implementation assignment; compatible .NET/Flutter pin resolution; shared migration order/reviewer; verified disposable databases; synthetic test-account setup. Before authenticated demo, verify trusted HTTPS/proxy/certificates. Before client UI, explicitly assign screens and approve the secure-storage dependency/version. Before session cleanup, settle retention/scheduling. SEC-01 and broader SEC-04/05/06/08/12 remain open only for their affected admin/resource operations.

## Progress / evidence

- 2026-10-24: requester approved ADR-007 direction and one technical table; authorized documentation-only branch/commit/push/PR and Issue plan/criteria update. Authentication implementation and real database changes remain explicitly forbidden for this task.
- 2026-10-24: inspected Issue/body/comments, root/project skills, architecture/security/API/model documents, Identity persistence and test fixture; documentation finalized in the dedicated feature checkout. Verification/publication evidence is reported in the documentation PR; all AUTH implementation criteria above remain pending.
