# Project Management — approved shared REST contract

**APPROVED direction and report-backed contract:** [requester decision, 2026-10-27](https://github.com/BuildPro-Team/BuildPro/issues/22#issuecomment-6449753366). This records the nine operations from the Step 2 review. **IMPLEMENTED in Step 4:** controllers, Application services, scoped reads, resource authorization and Development OpenAPI. [Backend evidence and client handoff](../implementation/PROJECT_MANAGEMENT_BACKEND.md). Backend, React and Android-first Flutter Project Management are implemented. Step 7.1 audit corrections are implemented with local regression evidence; current-head CI is tracked in [Draft PR #24](https://github.com/BuildPro-Team/BuildPro/pull/24). Independent human review is pending; PR #24 remains Draft, Issue #22 Open, and no merge has been performed. [React evidence](../implementation/PROJECT_MANAGEMENT_REACT.md) and [Flutter evidence](../implementation/PROJECT_MANAGEMENT_FLUTTER.md).

[Domain/database policy](../design/PROJECT_MANAGEMENT_CONTRACT.md) governs names/status/membership. Preserve ADR-007 Web HTTPS HttpOnly cookie + CSRF and native HTTPS opaque bearer/secure-storage transports. No refresh/JWT change or client-controlled tenant/actor/time.

## Exact DTOs and transport

- Project: {projectId:UUID,organizationId:UUID,name:string,status:"ACTIVE"|"COMPLETED",createdAt:UTC ISO8601 string}.
- Member: {projectId:UUID,userId:UUID,joinedAt:UTC ISO8601 string,fullName:string,buyerRoles:string[],etag:string}.
- EligibleUser: {userId:UUID,fullName:string,buyerRoles:string[]}.
- Page<T>: {data:T[],page:{number:int,size:int,totalItems:int64,totalPages:int64}}. Empty data is an array; totalPages is zero when totalItems is zero.
- buyerRoles contains only current MANAGER/SITE_ENGINEER/PROCUREMENT_OFFICER codes, sorted ordinally. Existing inactive members may appear in the Manager-only roster; rows never grant active access by themselves.
- Opaque Project revision has p-v1 prefix; member revision pm-v1. HTTP ETag is one strong quoted token. Member.etag contains the complete quoted header value so both clients can use it directly in DELETE If-Match. Add response also supplies this member ETag. No individual-member GET is required to obtain it.
- Completion expectedProjectRevision is the unquoted opaque Project revision from a Project ETag, not the ETag of a command URI. Never send an unrelated Project/member token.
- camelCase JSON, UTF8, no unknown/duplicate fields, 16 KiB maximum JSON command body; server timestamps/ownership/IDs are immutable. Domain name scalar/trim rules apply.
- All Project/member/selector responses, including early failures, use Cache-Control: no-store. Foreground routes are SessionActivity; background polling and /me are non-renewing. Future polling must not reuse activity-bearing routes as keepalive.

## Operations

All paths start /api/v1. M means current active Manager in the owning active construction organization. R means M or an active same-org E/P with current membership. Supplier-only/Administrator-only and supplier organizations do not gain access. Role union never bypasses context.

| Method/path | Authorization | Exact writable request | Success | Specific failures / conditions |
| --- | --- | --- | --- | --- |
| GET /projects | R scoped before query/count | Query below | 200 Page<Project> | 400 query; 403 ineligible context; scoped empty list permitted |
| GET /projects/{projectId} | R | None | 200 Project, Project ETag | 404 absent/concealed |
| POST /projects | M | {name:string} | 201 Project, Project ETag, Location /api/v1/projects/{id} | 422 name; atomic creator membership |
| PATCH /projects/{projectId} | M; ACTIVE | {name:string}; current Project If-Match | 200 Project, Project ETag | 409 completed; 412 stale; 428 missing precondition; no-op retains token |
| POST /projects/{projectId}/complete | M; ACTIVE | {expectedProjectRevision:string} | 200 Project, updated Project ETag | 409 stale parent revision, invalid transition, unfinished Tasks or unfulfilled issued POs; 422 missing/invalid revision |
| GET /projects/{projectId}/members | M | Query below | 200 Page<Member> | 404 absent/concealed Project |
| GET /projects/{projectId}/eligible-members | M | Query below | 200 Page<EligibleUser> | 404 absent/concealed Project; no broad user directory |
| POST /projects/{projectId}/members | M; allowed after completion | {userId:UUID} | 201 Member, member ETag, Location /api/v1/projects/{id}/members/{userId} | 409 existing association; same safe 404 for absent/other-tenant/inactive/no-buyer-role candidate |
| DELETE /projects/{projectId}/members/{userId} | M; allowed after completion | No body; current member If-Match | 204 no body | 404 absent/concealed; 412 stale/re-added grant; 428 missing precondition |

No Project DELETE, generic status PATCH, reopen/cancel, registration/provisioning, extra owner/role DTO, cross-organization selector or offline-write API.

## Query and pagination contract

page defaults to 1, must be ≥1; pageSize defaults to 25, range 1–100; reject (page−1)*pageSize beyond Int32 offset range. search is optional literal case-insensitive substring, exact boundary trimming, ≤200 Unicode scalars and no NUL/invalid Unicode. Treat SQL wildcard characters literally through parameterization/escaping. Project list optionally filters status ACTIVE/COMPLETED; unsupported values fail 400. Project sort is name, member/selector sort is fullName; direction asc(default)/desc only. Always add projectId/userId tie-breakers.

Scope, user eligibility and existing-member exclusion precede count/pagination. Use a consistent authorized read snapshot for count/items. Offset pages need not remain stable across later writes.

## Security/error semantics

Authorize actor/Project before querying candidate availability. Missing and concealed Project/member resources share RESOURCE_NOT_FOUND. Candidate search is Manager-only, same Project organization, current active eligible users, excluding already-added members; no email, password/hash, session, organization picker or unnecessary personal/status details. Direct candidate UUID mutation does not disclose another tenant. Roles/organization claims are hints only for clients; backend reloads current resource state.

ProblemDetails: {type?,title,status,code,requestId,errors?}; errors maps safe field names to message arrays, never submitted values. Existing AUTH_* errors retain their current semantics. Proposed report code names are fixed here as contract identifiers for Step 4 transport implementation:

| Status | Stable code / meaning |
| --- | --- |
| 400 | PROJECT_INVALID_REQUEST: malformed JSON/UUID/query/unknown fields or malformed/weak/wildcard/list If-Match; existing AUTH_CSRF_INVALID / AUTH_TRANSPORT_CONFLICT preserved |
| 401 | AUTH_REQUIRED: invalid/expired/revoked session |
| 403 | ACCESS_DENIED: actor lacks role/context; do not probe target existence |
| 404 | RESOURCE_NOT_FOUND: missing/concealed Project/member/unavailable candidate |
| 409 | PROJECT_INVALID_TRANSITION; PROJECT_MEMBER_EXISTS; PROJECT_MEMBER_ASSIGNED_TASK; PROJECT_VERSION_CONFLICT for stale completion revision; PROJECT_HAS_UNFINISHED_TASKS; PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS |
| 412 | PROJECT_VERSION_CONFLICT for stale conditional rename/member removal |
| 413 | PROJECT_PAYLOAD_TOO_LARGE |
| 415 | PROJECT_UNSUPPORTED_MEDIA_TYPE |
| 422 | PROJECT_VALIDATION_FAILED, safe name/userId/expectedProjectRevision field errors |
| 428 | PROJECT_PRECONDITION_REQUIRED |
| 503 | PROJECT_UNAVAILABLE for Project storage; AUTH_UNAVAILABLE for required auth storage |
| 500 | Sanitized unexpected failure using existing global error behavior |

If-Match accepts exactly one current strong token for that resource; quote syntax belongs to HTTP, opaque revision belongs to Application. Missing resources/visibility failures are evaluated without exposing their revision. A stale completion token is an explicit parent command conflict, not a cross-URI HTTP precondition. Completion evaluates the revision and lifecycle before checking for unfinished Tasks, then checks issued Purchase Order items for a positive ordered-minus-confirmed-accepted balance. Both clients display actionable delivery guidance for `PROJECT_HAS_UNFULFILLED_PURCHASE_ORDERS`. [Project completion policy](../design/PROJECT_MANAGEMENT_CONTRACT.md#completion-eligibility).

No automatic create/update/complete/member-write replay. A lost create response may leave an unknown outcome (duplicate names are legal): refresh and require deliberate user action; no exactly-once guarantee or new idempotency persistence is implied.

## Implementation and client handoff

Step 4 implements Controllers/ProjectsController, API DTO/If-Match/error/activity/cache helpers and OpenAPI schemas; Application Project service/scoped query ports; Infrastructure authorized list/detail/roster/selector reads plus the guarded write adapter; DI/unavailable adapters; HTTP auth/tenant/CSRF/bearer/OpenAPI tests. Generated OpenAPI is available at /openapi/v1.json in Development, following the existing API convention. No schema migration or client change is added by Step 4.

React: extend AuthenticationGate/AppLayout; auth-owned HTTPS cookie/CSRF request boundary and session-generation guarded 401 handling. Flutter: one root AuthController, origin-bound secure storage, bearer-only no redirects, guarded navigation and epoch-safe 401 deletion. Both consume member.etag from roster/add before conditional removal and handle 400/401/403/404/409/412/422/428/503 with loading/empty/error states. Resource denial is not logout; transient failure preserves valid credentials. No client implementation is claimed here.
