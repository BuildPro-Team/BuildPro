# Project Management backend — Step 4 Knowledge Pack

Issue [#22](https://github.com/BuildPro-Team/BuildPro/issues/22) remains OPEN. [Approved decisions](https://github.com/BuildPro-Team/BuildPro/issues/22#issuecomment-6449753366), [domain/database contract](../design/PROJECT_MANAGEMENT_CONTRACT.md), [exact API contract](../architecture/PROJECT_MANAGEMENT_API_CONTRACT.md), [plan](../ai/plans/22-project-management.md). Step 4 continues feature/22-project-management from 3eb978c on verified main ffe7b0b; it preserves the Step 3 schema and all existing migrations.

## Implemented architecture and files

- [ProjectService](../../backend/src/BuildPro.Application/Projects/ProjectService.cs) validates names, Unicode search, paging, completion revisions and candidate IDs, then orchestrates the existing guarded command port or new [query contracts](../../backend/src/BuildPro.Application/Projects/ProjectQueryContracts.cs). Application contains no HTTP/EF dependency.
- [PostgresProjectQueries](../../backend/src/BuildPro.Infrastructure/Projects/PostgresProjectQueries.cs) revalidates the authoritative actor/organization/current roles, scopes Project membership and returns safe projections. Reads use one fresh primary repeatable-read transaction for permission checks, counts, items and revision data, with no tracked mutations. [PostgresProjectStore](../../backend/src/BuildPro.Infrastructure/Projects/PostgresProjectStore.cs) retains Step 3's locked write protocol; only its shared storage-failure classifier visibility/comment changed. [Unavailable adapters](../../backend/src/BuildPro.Infrastructure/Projects/UnavailableProjectStore.cs) fail closed without a configured database.
- [ProjectsController](../../backend/src/BuildPro.Api/Controllers/ProjectsController.cs) provides the nine approved operations. [HTTP mapping](../../backend/src/BuildPro.Api/Projects/ProjectHttp.cs), [DTOs](../../backend/src/BuildPro.Api/Projects/ProjectDtos.cs), [strict body filter](../../backend/src/BuildPro.Api/Projects/ProjectBodyAttribute.cs), [query/cache boundary](../../backend/src/BuildPro.Api/Projects/ProjectApiAttribute.cs), [coarse role policies](../../backend/src/BuildPro.Api/Projects/ProjectAuthorization.cs) and [OpenAPI transformers](../../backend/src/BuildPro.Api/Projects/ProjectOpenApi.cs) own transport concerns. Controllers do not query EF or mutate Domain entities.
- Program and Infrastructure DI register the new services/policies/transformers and actual/unavailable ports. Project no-store middleware precedes auth/CSRF so early errors are covered. Existing authentication code and transports are unchanged.

No schema/dependency changes, Project deletion, arbitrary status PATCH, reopen/cancel, registration, Task feature or client screen is introduced.

## Endpoint and permission matrix

All routes use `/api/v1`. M is an active Manager of the owning active construction organization, independent of membership. R is M or an active same-org Engineer/Procurement user with current membership. Relevant capabilities combine only inside that scope; Supplier/Admin-only identities have no grant.

| Operation | Gate | Success / conditional behavior |
| --- | --- | --- |
| GET /projects | R | 200 scoped page; filter before total/count/offset |
| GET /projects/{projectId} | R | 200 Project + strong Project ETag |
| POST /projects | M | 201 Project + Location/ETag; atomic creator enrollment |
| PATCH /projects/{projectId} | M, ACTIVE | 200 + ETag; If-Match required; normalized no-op preserves revision |
| POST /projects/{projectId}/complete | M, ACTIVE, Tasks complete and issued POs fulfilled | 200 + ETag; explicit unquoted expectedProjectRevision |
| GET /projects/{projectId}/members | M | 200 page; each row exposes exact quoted member.etag |
| GET /projects/{projectId}/eligible-members | M | 200 page; active own-org buyers excluding current members |
| POST /projects/{projectId}/members | M | 201 Member + Location/member ETag; also allowed after completion |
| DELETE /projects/{projectId}/members/{userId} | M | 204; current member If-Match; also allowed after completion |

Site Engineers and Procurement Officers have no management/roster/selector capability. Supplier invitation is not Project membership. System Administrator role and null organization never imply tenant access. A Manager who removes their own membership retains own-org management authority.

## Request, query and error behavior

Explicit camelCase DTOs expose only the contract fields. JSON commands are bounded to 16 KiB, UTF8, one exact documented property; unknown/duplicate/case-alias fields and invalid shapes are rejected. Semantic missing/null/invalid fields receive safe 422 field errors; malformed JSON/UUID/query is 400. DELETE rejects a nonempty body. No submitted values are echoed in ProblemDetails.

Project sort is name, roster/selector sort is fullName, with UUID tie-breakers in the selected direction. Page defaults 1/25, maximum size 100, bounded Int32 offset. Search trims the exact approved boundary set, counts valid Unicode scalars (maximum 200), rejects NUL/malformed Unicode, preserves composition and treats SQL %, _ and backslash literally through parameterized escaped ILIKE. Optional status is ACTIVE/COMPLETED. Unknown/duplicate query parameters are rejected. Empty scoped results have data=[] and totalPages=0.

Coarse ASP.NET role gates run before model/body processing; stores independently reload current context/resource scope. Authorized Managers probe candidate availability only after their Project is authorized. Missing/concealed Projects/members and unavailable candidates use RESOURCE_NOT_FOUND (404). Supplier/Admin-only and invalid buyer context receive ACCESS_DENIED (403). Validation/transition/duplicate/stale/outage codes follow the approved contract. AUTH_* codes and cookie-clearing semantics remain owned by Authentication.

## Concurrency, revocation and authentication

Project/member revisions retain distinct p-v1/pm-v1 resource-bound shadow-xmin digests. HTTP quotes tokens; member.etag is already quoted for direct DELETE If-Match use. No new physical revision fields or idempotency table. Missing conditional headers=428, malformed/weak/wildcard/list/wrong-kind headers=400, stale rename/removal=412, stale completion body revision=409. Tokens from another resource or removed/re-added grant cannot modify the target. No automatic write replay.

Writes keep Organization(shared) → sorted affected Users(shared) → Project(update) lock ordering and current-state revalidation after waits. Completion freezes business details while permitting access administration. The write store checks unfinished Tasks, then uses the same database-side confirmed-acceptance predicate as dashboard fulfillment totals. The query is scoped to the Project and returns only whether an issued PO item has open demand. [F67-01 policy and locking](../design/PROJECT_MANAGEMENT_CONTRACT.md#completion-eligibility). Role/status/organization changes retain existing Identity/session revocation discipline. A removed member loses subsequent scoped access; deactivation retains the association but revokes sessions/access, and reactivation requires new login before membership can restore access.

Reads started before a concurrent revocation/removal commit may finish from their existing snapshot. A subsequent request uses a fresh snapshot and sees the committed change. This is the accepted in-flight request boundary, not a positive authorization cache.

Web uses existing trusted HTTPS HttpOnly cookie plus CSRF on writes, including fresh identity-bound CSRF after login. Mobile uses the same APIs with opaque bearer only. Conflicting carriers, untrusted origins and insecure credential-bearing HTTP remain rejected by existing auth middleware. All routed Project responses are no-store; all nine foreground actions are SessionActivity, while /me remains non-renewing. These routes must not be reused as background keepalive polling.

## Executed verification

Task-local official .NET SDK 10.0.402, repository EF tool 10.0.13, actual PostgreSQL 18.6. Original seven dirty-checkout files were preserved by SHA-256 comparison. Tests used only the verified owned private cluster, owner-only Unix socket, no TCP listener; runner checks data directory/version/ownership/isolation before dotnet commands. No shared/buildpro_dev/production target was used.

Commands ran in the dedicated worktree through the ignored task runner:

```sh
python3 artifacts/run_dotnet.py restore backend/BuildPro.slnx --ignore-failed-sources -p:NuGetAudit=false
python3 artifacts/run_dotnet.py build backend/BuildPro.slnx -c Release --no-restore
python3 artifacts/run_dotnet.py test backend/BuildPro.slnx -c Release --no-build --logger 'trx;LogFilePrefix=projects-step4-final'
python3 artifacts/run_dotnet.py ef migrations has-pending-model-changes --project backend/src/BuildPro.Infrastructure --startup-project backend/src/BuildPro.Api --configuration Release --no-build
```

| Check | Result |
| --- | --- |
| Restore | Passed using existing cache; online NuGet audit disabled for this invocation; no dependencies changed |
| Release build | Passed, 0 warnings, 0 errors |
| Full Unit suite | 127 passed, 0 failed, 0 skipped |
| Full Integration suite | 182 passed, 0 failed, 0 skipped |
| Total backend | **309 passed, 0 failed, 0 skipped**; existing Authentication/Identity/Catalog included |
| EF model parity | Passed; no changes since last migration; migration/designer/snapshot untouched |
| New C# formatting | Passed: dotnet format whitespace backend --folder --verify-no-changes --include with the 16 new C# paths |
| AI configuration / validator tests | Passed: 37 files, 16 skills, 0 errors; 17 tests, 0 failed/skipped |
| Changed-document links / diff / source safety | Passed: 110 local targets; original seven file hashes unchanged; no schema/client/workflow changes or credential patterns found |

[Application tests](../../backend/tests/BuildPro.UnitTests/Projects/ProjectServiceTests.cs) cover scalar/runtime malformed Unicode and no-dispatch validation. [API tests](../../backend/tests/BuildPro.IntegrationTests/Projects/ProjectApiTests.cs) run both real session transports across all nine routes; tenant/role/resource/candidate denial; membership loss/inactivation/reactivation/current-role changes; Unicode/strict JSON/media/body/paging validation; stale/no-op/parallel commands; removed/re-added and cross-Project grant protection; required activity/auth/Project storage failures and single-attempt rollback. [Query tests](../../backend/tests/BuildPro.IntegrationTests/Projects/ProjectQueryTests.cs) use signals to remove membership between count/items and prove a consistent in-flight page plus fresh subsequent denial. They also independently recheck actor scope/current roles and verify roster revisions match guarded deletion. [OpenAPI tests](../../backend/tests/BuildPro.IntegrationTests/Projects/ProjectOpenApiTests.cs) enforce exactly nine operations, DTO fields, response statuses, security alternatives, conditional/cache/ETag/Location headers and query constraints. Existing Step 3 PostgreSQL migration/upgrade/constraint/race tests remain included.

The first API run exposed EF translation failure in the roster's positional-record projection; an anonymous SQL projection before filtering/ordering fixed it. Two malformed-Unicode unit cases initially used attribute metadata that replaced unpaired surrogates; runtime-built strings now test the actual invalid UTF16 values. Final passing results follow these corrections. Initial private-cluster restart needed its original explicit no-TCP socket options. A final solution-mode formatting invocation hit permission-review timeout and sandbox MSBuild-pipe limits; supported folder-mode whitespace verification passed without IPC/database access. No local verification blocker remains.

GitHub CI and human review are separate from local evidence. Draft PR/CI outcomes are recorded in the final Step 4 report and PR; no human approval or merge is claimed. React/Flutter Project screens, real browser Project API integration and native Android Project verification remain unimplemented/unrun.

## Historical Step 4 handoff — superseded for React by Step 5

The [React Knowledge Pack](PROJECT_MANAGEMENT_REACT.md) records the implemented Web milestone and current verification. The following was the Step 4 handoff; its unimplemented React claims describe that earlier checkpoint. Flutter remains pending.

### React Web assignment at Step 4

Build Project list/search/status/pagination, Manager create form, scoped detail/rename/complete, Manager roster/eligible picker/add/remove and E/P read-only workflows. Integrate existing AuthenticationGate and AppLayout navigation while preserving Account/logout; use existing tokens/shared components.

Extend the auth-owned same-origin HTTPS transport/session-generation boundary rather than the public HTTP health client. Keep cookies same-origin, redirects blocked, no-store, bounded cancellation/deadlines and fresh in-memory CSRF for unsafe writes. Parse Project/member ETags; send exact If-Match; strip Project ETag quotes only for expectedProjectRevision. Do not automatically replay writes. Current roles guide UI only; server scope remains authoritative. 403/404 do not log out, 401 clears only the matching session generation, and network/503 preserve valid credentials.

Add adapter/model tests, rendered form/navigation/accessibility/loading/empty/validation/stale-state tests, and real same-origin trusted HTTPS cookie/CSRF/PostgreSQL workflows for Manager and E/P plus denied tenant/Supplier cases. Refresh safely after membership changes. Flutter remains a later milestone. Issue #22 stays open until both clients, real integration, tests, documentation and human review are complete.

## Five defense questions

1. **Why role gates plus scoped stores?** Role claims classify a capability, while current actor/organization/Project membership decides the specific resource. A known UUID or Manager label alone is insufficient.
2. **Why one read snapshot?** A concurrent member removal between count/items must not produce inconsistent page metadata. The next request sees the committed removal; an already-started read has a defined snapshot.
3. **How do both clients obtain a removal token?** The Manager roster exposes member.etag as the full quoted header value; add returns the same field and ETag header. No extra member-detail endpoint is needed.
4. **Why 409 for completion but 412 for rename/delete?** Completion carries an explicit parent revision in its command body; rename/delete use HTTP If-Match on their own resource representations.
5. **Why keep the PR draft?** Backend correctness is one milestone. React, Flutter and real client integration are mandatory Issue acceptance criteria and remain pending; CI/human review are independent gates.
