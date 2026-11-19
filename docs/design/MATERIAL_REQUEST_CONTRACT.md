# Material Requests contract — MR-D01 through MR-D07

**Status:** PRODUCT DECISIONS APPROVED by project owner, 2026-11-15. **INDEPENDENT TECHNICAL/SECURITY/DATABASE REVIEW PENDING.**
**Issue:** [#34](https://github.com/BuildPro-Team/BuildPro/issues/34) (owner @Ahmad501-ai; reviewer @alaa452).
**Implementation:** IMPLEMENTED ON BRANCH `feature/34-material-requests`, **NOT APPROVED**. The project owner authorized a feature-branch implementation on 2026-11-19 ahead of independent review. Every §10 OPEN item is resolved there only as a **PROPOSED** decision (see §11), pending @alaa452's sign-off. The branch must not merge until that sign-off is recorded. Before that authorization, this document authorized only documentation and planning, not entities, migrations, APIs, React or Flutter implementation. Issue #31 remains an open QA gate for catalog-dependent integration; #23 Task Management is not implemented. #32 was closed in GitHub at document preparation; verify its documented manual-protection policy and actual review checks before implementation.

This contract records seven requester-selected product choices, independently of technical approval. Reviewers may request actionable corrections. Resolve them before implementing affected code, and do not present GitHub approval as existing until recorded.

## 1. Authority, model and non-goals

Use [D01–D06](DECISIONS.md), [Data Dictionary](DATA_DICTIONARY.md), [ERD](ERD.puml), [database rules](DATABASE_RULES_AND_CONSTRAINTS.md), [role matrix](../ROLE_PERMISSION_MATRIX.md), [security](../architecture/SECURITY_AND_AUTHORIZATION.md), [proposed API plan](../architecture/API_CONTRACT_PLAN.md), [Task contract](TASK_MANAGEMENT_CONTRACT.md), and [Catalog contract](MATERIAL_CATALOG_DATABASE_CONTRACT.md). Where older drafts differ, this requester-approved contract refines only Material Requests decisions; do not silently expand the logical model.

**Approved logical fields:**
- `MaterialRequest` (8): `material_request_id`, `project_id`, nullable `task_id`, `requested_by_user_id`, `status`, nullable `priority`, nullable `required_date`, `created_at`.
- `MaterialRequestItem` (6): `material_request_item_id`, `material_request_id`, `material_id`, `requested_quantity`, `unit`, nullable `specification`.
- `MaterialRequestDecision` (6) remains owned by **Issue #35**: `material_request_decision_id`, `material_request_id`, `decided_by_user_id`, `decision`, nullable `comments`, `decided_at`. The approval flow must update request state and append decision atomically.

No request `notes` field, independent revision/history entity, duplicate Material line, arbitrary status PATCH, auto-generated Task demand, unit conversion or `RFQMaterialRequest` header junction is added. The UC-14 example mentions notes, but the authoritative eight-field model has no notes property; this is an explicit scope conflict, not permission to invent a field.

## 2. Product decisions — selected Option A for all seven

| Decision | Owner-approved product policy | Independent review |
| --- | --- | --- |
| **MR-D01** | `DRAFT`, `PENDING_APPROVAL`, `MODIFICATION_REQUESTED`, `APPROVED`, `REJECTED`; modification return may be edited/resubmitted; rejection terminal; approved immutable | Pending |
| **MR-D02** | Only originating, currently eligible Site Engineer edits/submits their own request; M reads own-organization authorized projects and decides separately; current Project-member E/P read their scoped projects; Supplier and Admin-only no general access | Pending |
| **MR-D03** | Exact positive decimal JSON **string**, max 15 integer digits/3 fractional, finite/no exponent/no rounding; `unit` server-snapshotted from current Catalog `Material.DefaultUnit`; no user unit override/conversion | Pending |
| **MR-D04** | One `material_id` per request; add/modify/remove lines during `DRAFT` or `MODIFICATION_REQUESTED` by owner; `materialId` immutable on line PATCH; no edits under review/approved/rejected | Pending |
| **MR-D05** | `project_id` required; `task_id` optional and same-project; no automatic TaskMaterialRequirement copy/quantity mutation; multiple requests may reference same Task; linked task cannot change after submit | Pending |
| **MR-D06** | Explicit REST commands, strong resource-bound ETags, mandatory exact `If-Match` on all mutations after resource creation; aggregate request revision changes on line mutations; no auto-retry business writes | Pending |
| **MR-D07** | Modular Monolith and clear owners: #23 Task, #34 MR draft/items/submit, #35 Manager decisions, #36 RFQ. Shared schema/navigation/Catalog-detector changes have a single coordinated owner per stage | Pending |

## 3. State machine and mutation rules (MR-D01/MR-D04)

| State | Allowed operation | Result / constraint |
| --- | --- | --- |
| `DRAFT` | Originating eligible E edits header/lines, adds/removes lines | Remains `DRAFT`; zero lines permitted |
| `DRAFT` | Originating eligible E submits with >=1 valid line | `PENDING_APPROVAL`, content frozen |
| `PENDING_APPROVAL` | Manager approves (Issue #35) | `APPROVED`, immutable demand; decision history appended |
| `PENDING_APPROVAL` | Manager rejects (Issue #35) | `REJECTED`, terminal |
| `PENDING_APPROVAL` | Manager requests modification (Issue #35) | `MODIFICATION_REQUESTED`, decision history appended |
| `MODIFICATION_REQUESTED` | Original eligible E edits header/lines or resubmits with >=1 valid line | Remains in modification state while editing; submit returns `PENDING_APPROVAL` |
| `APPROVED` / `REJECTED` | Any line/header write, reopen, delete | Deny; no mutation |
| Any | Arbitrary client-supplied status change | Deny; state changes only through named commands |

Status and decision tokens are requester-approved **contract vocabulary**. Physical storage type/constraint and transition check implementation require independent review. No approval endpoints or `MaterialRequestDecision` persistence may be claimed as delivered by Issue #34 alone.

When draft lines change, the *parent request* ETag also changes; a concurrent submit based on a previous item set must not succeed. Business operations are atomic; normalized no-ops should not bump revisions if this can be proved in persistence. Avoid silently discarding existing data.

## 4. Authorization and resource isolation (MR-D02)

- Read: active M within owning active construction organization; active E/P with current authorized Project membership. All list counts, direct lookups, item accesses and decision-history projections are organization/Project scoped.
- Create/edit/add/remove/submit: current `SITE_ENGINEER`, currently eligible member of same active Project, and `requested_by_user_id == authenticated actor`; actor/requester IDs derive from server identity, never a client-supplied requester/tenant value.
- Manager may view and perform #35 manager-only decisions; **may not alter E's draft content**. Other E/P may read only within authorized project; no edits. Supplier, RFQ invitation, System Administrator-only and out-of-tenant actors are not permission grants.
- Role revocation, user/organization deactivation and Project membership removal are checked **at time of action**, including concurrent state changes. Do not erase historical creator/decision identities.
- Resource concealment and error precedence follow current API/security conventions; resource existence must not leak across tenant/project boundaries. Dual roles never override resource scope.

## 5. Quantities, materials and line uniqueness (MR-D03/MR-D04)

- API `requestedQuantity` is a JSON ASCII decimal **string** (e.g., `"250.500"`), not JSON floating number; strictly positive, at most fifteen integer digits and three fractional digits, no `+`/`-`, exponent, NaN, Infinity or rounding. Reject invalid lexical forms at API boundary; exact fractional/digit validation must be mirrored with database numeric/check behavior and PostgreSQL 18 tests.
- Server reads current global Catalog Material and snapshots its `DefaultUnit` into immutable `MaterialRequestItem.unit`; no client-specified `unit` on create/PATCH. No implicit unit conversion or comparison across incompatible units.
- Proposed database guard `UNIQUE(material_request_id, material_id)` (a full request-line uniqueness invariant independent of specification); duplicate add returns a stable conflict, never silently combines quantities.
- `materialId` cannot be replaced by PATCH. An erroneous line may be deleted and a new material selected only in editable states. `requestedQuantity` and nullable `specification` may be patched in editable states; specification limit, allowed Unicode and material-compatibility rules remain **OPEN technical details**—do not invent lengths or allow unsafe data.
- Extending Material Catalog's *fail-closed* inbound-reference detector for `MaterialRequestItem.material_id` and coordinating material row locks is mandatory before the new FK can ship. Unrecognized inbound FKs remain fail-closed. Historical semantic immutability must continue to hold.

## 6. Optional Task integration (MR-D05)

- Request always belongs to one Project. `taskId: null` is valid. When `taskId` is non-null, the referenced Task **must** belong to the same Project and access must be independently authorized; a plain FK without same-project check is insufficient.
- The Task reference may be selected or cleared by the eligible owner **before the first submission while `DRAFT`**. Following the first submission, `taskId` is immutable, including when the request is later `MODIFICATION_REQUESTED`. Returned requests may edit allowed header/line content but cannot retarget the original Task.
- Task selection never auto-copies TaskMaterialRequirement lines and never updates task quantities. Task Material planning and actual material demand have independent lifecycles.
- **Dependency gate:** Task table/API from #23 are not implemented. Do not create a broken FK or accept arbitrary unverified task IDs. Review staged delivery: task-independent MRs may initially accept `taskId: null` only if an explicitly reviewed incremental contract/migration path is approved; otherwise wait for #23 before Task-linked writes. Keep final logical model unchanged.

## 7. Proposed HTTP contract (MR-D06) — subject to implementation review

| Method | Route | Owner / intent |
| --- | --- | --- |
| GET / POST | `/api/v1/projects/{projectId}/material-requests` | Scoped list / originating E creates draft |
| GET / PATCH | `/api/v1/material-requests/{requestId}` | Scoped detail / owner editable header fields only |
| POST | `/api/v1/material-requests/{requestId}/items` | Eligible owner adds Catalog line |
| PATCH / DELETE | `/api/v1/material-request-items/{itemId}` | Eligible owner modifies quantity/specification or removes line before review |
| POST | `/api/v1/material-requests/{requestId}/submit` | Eligible owner guarded submission or resubmission |

**Not included in #34:** `approve`, `reject`, `request-modification`, Manager pending queue and immutable decision history persistence, owned by #35. #34's read-side may show state, but must not fabricate decision history.

Draft create accepts approved header fields (optional `taskId`, optional `priority`, optional date-only `requiredDate`); server sets requester, status, ID and timestamp. No arbitrary `status` or `requestedByUserId` in request DTO. Item create accepts `materialId`, `requestedQuantity`, optionally `specification`; unit is server-derived. Item PATCH permits `requestedQuantity`/`specification` only, with precise presence/null semantics to be technically reviewed. Unknown/duplicate JSON names must be rejected. The existing proposed API plan's illustrative priority `HIGH` and field examples do **not** approve a priority enum.

All mutations after creation, including add/remove/submit and line PATCH, require a current strong, resource-bound `If-Match`. Parent ETag protects aggregate request; line mutation must enforce parent freshness even when a line-specific ETag is used. Define exact header ownership, mismatch precedence and response ETag transport in independent API review before coding. Do not expose raw PostgreSQL `xmin` or retry writes automatically. HTTP failures: 400 malformed, 401 unauthenticated, 403 denied role, 404 concealed resource, 409 state/duplicate, 412 stale ETag, 413 size, 415 media type, 422 domain, 428 missing conditional header, 503 unavailable/fail-closed; sanitized ProblemDetails only. Confirm exact precedence and per-endpoint error tests with reviewers.

## 8. Feature ownership, coordination and compatibility (MR-D07)

- **#23 Task Management (Ahmad):** Task/TaskMaterialRequirement and task-level permissions. **#34 MR (Ahmad):** draft header/items/submit/read. **#35 Approvals (Alaa):** approval/rejection/return decisions and authoritative append-only history. **#36 RFQ (Ahmad):** approved demand sourcing through `RFQItemSource` only.
- #35 must reuse #34 status/transaction/concurrency interfaces rather than bypassing its guards; decision and status commit together. The approved line content stays immutable, including while it is sourced by RFQs.
- #36 must inspect current approved, same-project MR items before RFQ issuance; later allocation balances are guarded transactionally. No separate `RFQMaterialRequest` junction.
- Coordinate **one owner at a time** for EF model/migrations/snapshot, Catalog reference detector, shared Project navigation, auth transports and API/OpenAPI conventions. Changes to shared paths must be based on current `main` and reviewed across features. Do not conflate feature ownership with authorization to modify other developer worktrees.
- Web: real same-origin HTTPS cookie/CSRF via existing auth transport; Flutter: auth-owned strict HTTPS Bearer and OS secure storage. No mock-only acceptance.

## 9. Acceptance evidence and mandatory review

No tests are claimed to have run by publishing this document. Before Issue #34 closes:
1. D01/D04 transition + actor/state/action tests; zero-line submit failure, duplicate line, immutable approved/rejected and returned-for-modification scenarios; 15/3 quantity and Unicode/specification bounds.
2. Cross-tenant/project/membership, wrong actor/role, Supplier/Admin-only denial and concealed direct-ID tests; role revocation and concurrent submit/edit/line update.
3. PostgreSQL 18 **owned disposable** database: fresh migration, upgrade/reapply, mapping parity; FK/check/unique constraints and Catalog detector reference-immutability/lock races. Never mutate shared `buildpro_dev`/production.
4. Strong conditional mutation tests for aggregate and item changes; full sanitized HTTP/error matrix, real cookie/CSRF and bearer integration.
5. React and Flutter project-scoped list/detail/draft/submit/status, real Catalog picker, input preservation, empty/loading/error/retry, ETag/conflict, auth logout/revocation/cancellation, accessibility; real trusted-HTTPS Web and Android integration.
6. Auth/Project/Catalog regression; any Task linked path only after #23 is approved and implemented. Exact-head CI, independent human reviewer and human-only merge, updated OpenAPI, role/security documents and engineering knowledge pack.

## 10. Explicit OPEN technical decisions / blockers

The following remain **not approved** by selecting MR-D01–MR-D07:
- Physical enum mapping and priority vocabulary/semantics; optional `priority` in logical model is not permission to invent codes.
- Specification normalization, length and special characters; nullable PATCH semantics and unknown/duplicate properties exact parsing behavior.
- PostgreSQL physical numeric/check design and lexical canonicalization (including zero spelling/leading zero handling), unit compatibility and error mapping.
- Exact ETag scope (parent vs per-line), lock order including Project/Catalog/material reference detector, revision behavior and rollback semantics.
- Staged nullable Task FK and delivery order relative to #23; precise safe handling of a Task moved/removed (if ever allowed by separately approved policy).
- Handoff transaction/API boundary for #35 decision-history + request state; request read projections and priority interaction with later approval queues.
- #31 post-merge Catalog QA remains OPEN; #32 closed in GitHub does not independently certify platform-enforced branch protection. Review and record enforceability/reviewer evidence.

**Next action:** @alaa452 independently reviews MR-D01–MR-D07 against D01/D04, schema/authorization/API/lock/ETag, makes blocking amendments or explicitly signs off with testable decisions. Resolve all OPEN details needed for implementation before creating MR entities, database migrations, API handlers or clients. Keep #34 OPEN until complete full-stack delivery.

## 11. Implementation proposal — PROPOSED technical decisions (pending @alaa452)

**Status:** IMPLEMENTED ON BRANCH `feature/34-material-requests`, NOT APPROVED. Each row resolves a §10 OPEN item by reusing an existing, already-reviewed BuildPro pattern. None of them changes MR-D01–MR-D07. The reviewer may accept, amend or reject any row. Any amendment must land before merge.

| §10 OPEN item | PROPOSED resolution | Reused pattern |
| --- | --- | --- |
| Physical model | `material_requests(material_request_id uuid PK, project_id FK, requested_by_user_id FK, status varchar(32), required_date date NULL, created_at timestamptz)` and `material_request_items(material_request_item_id uuid PK, material_request_id FK, material_id FK, requested_quantity numeric, unit varchar(32), specification varchar NULL)`. All FKs `RESTRICT`. UUIDv7 IDs. `xmin` concurrency tokens. Additive migration `AddMaterialRequests`. | Project / Catalog persistence |
| Task linkage (staged) | Owner decision 2026-11-19: `taskId` accepts only absent/`null`, and a non-null value is a 422 on `taskId`. There is no `task_id` column or FK until #23 ships. A later additive migration adds the nullable same-project FK. The logical model is unchanged. | MR-D05 dependency gate |
| Priority | Owner decision 2026-11-19: omitted from API and schema until a vocabulary is approved. `priority` in a body is rejected as an unknown field (400). | §10 "no invented codes" |
| Status storage | Enum ↔ UPPER token converter with `CHECK (status IN (…5 tokens…))`. | `ProjectConfiguration` |
| Quantity | API string grammar `^(?:0\|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?$` and > 0. Parsed with invariant `decimal`; no float, no rounding. DB unconstrained `numeric` (no typmod, so PostgreSQL never coerces the written scale) with `CHECK (q > 0 AND q < 1e15 AND scale(q) <= 3)`; NaN/±Infinity fail `q < 1e15`. The original `q = round(q, 3)` check compared numerically and accepted `1.0000`; it is replaced by the forward-only migration `CorrectMaterialRequestQuantityScale` (F54-01), which fails without rewriting data if an existing row violates the new check. Stored values are re-validated on read by scale, not by equality. The response echoes the stored scale (`"250.500"`). A numerically equal PATCH is a no-op that keeps the revision. | Task contract TM-13 grammar |
| Unit | Snapshot of `Material.DefaultUnit`, read under `materials … FOR KEY SHARE`. Immutable after insert. | MR-D03 |
| Specification | Catalog `Material.Specification` policy: boundary trim, empty → null, NUL/ill-formed rejected, ≤ 2000 Unicode scalars, with a mirrored DB CHECK. Item PATCH: an omitted property is unchanged; explicit `null` clears. | Catalog text rules |
| `requiredDate` | Optional strict `YYYY-MM-DD` (`DateOnly`). Past dates allowed. `null` clears. No other bound: clients offer the whole representable range `0001-01-01`–`9999-12-31` and handle it as a calendar date with no time-zone conversion (F54-02). | Task due-date rule |
| JSON bodies | utf-8 `application/json` object of ≤ 16 KiB. Allow-listed names only; unknown or duplicate names give 400; values must be string or null. DELETE and submit take no body. | `ProjectBodyAttribute` |
| ETag scope | One strong aggregate tag `"mr-v1.<43 base64url>"`: a length-prefixed SHA-256 over the request fields, the request `xmin`, and every item (id, `xmin`, quantity, unit, specification) ordered by id. Every mutation after create (header PATCH, item add/PATCH/DELETE, submit) requires the **parent** tag in `If-Match`; a line change therefore moves the parent tag. Mutations return 200/201 with full detail plus the new `ETag`. Raw `xmin` is never exposed, and writes are never retried. | `ProjectRevision` |
| Lock order | One READ COMMITTED transaction: `organizations FOR SHARE` → `users FOR SHARE` → `projects FOR SHARE` → `material_requests FOR UPDATE` → `materials FOR KEY SHARE`. Then the actor, role and membership are re-checked (404/403), an added line's Material is locked and must exist (422), the tag is recomputed (412), the request and Project state rules are applied (409), and the change is saved. Reads use REPEATABLE READ snapshots. | `PostgresProjectStore` |
| Error precedence | 401 → policy 403 → concealed 404 → 428/400 `If-Match` → 400/413/415 body → 422 field → 412 stale → 409 state/duplicate → 422 `MATERIAL_REQUEST_EMPTY` → 503. **Implementation (F54-03):** authentication, CSRF and the role policy run as middleware; then one MVC resource filter, ordered before the query guard, body filter and model binding, asks the store for write scope using the *same* access rule the command re-checks under locks, and only then validates `If-Match`. The in-scope non-originator 403 (see Authorization) is decided at the concealment step, so it also precedes `If-Match` and body errors (clarification, no change of who may do what). A non-UUID route identifier is a concealed 404. Inside the command, the Catalog existence 422 precedes 412, and Project-not-`ACTIVE` 409 follows 412. | Project API |
| Error codes | `MATERIAL_REQUEST_INVALID_REQUEST`, `_VALIDATION_FAILED` (field), `_EMPTY`, `_INVALID_TRANSITION`, `_ITEM_EXISTS`, `_VERSION_CONFLICT`, `_PRECONDITION_REQUIRED`, `_PAYLOAD_TOO_LARGE`, `_UNSUPPORTED_MEDIA_TYPE`, `_UNAVAILABLE`, plus shared `ACCESS_DENIED` / `RESOURCE_NOT_FOUND`. | Project/Catalog codes |
| Authorization | Read: active Manager in the owning active ConstructionCompany, or active E/P who is a current member. Others get a concealed 404. Write: `SITE_ENGINEER`, current member, `requested_by == actor` (otherwise 403 for in-scope readers), Project `ACTIVE` (otherwise 409), all re-checked after locks. Supplier and Admin-only are denied by policy (403). | MR-D02 / Project scope |
| Catalog detector | The detector allow-lists `material_request_items.fk_material_request_items_materials`. `referenced = EXISTS(material_request_items WHERE material_id = ANY(...))`, so a referenced Material's name/unit/category become immutable (`MATERIAL_REFERENCED_IMMUTABLE`). Any other inbound FK still fails closed (503). An item insert's `FOR KEY SHARE` conflicts with the Catalog's `FOR UPDATE`, which closes the race. | Catalog SEC-08 detector |
| #35 handoff | #34 ships no decision commands or history. #35 must reuse the same lock order and revision and change status plus decision atomically. | MR-D07 |

Still OPEN after this proposal: #50, real trusted-HTTPS Web/Android evidence (CI), and independent human review.

**#31 status (2026-11-19):** the PR #54 engineering review reports Issue #31 as CLOSED in GitHub, superseding the §10 line that lists it as OPEN. Its closure reason and discussion could not be inspected from the implementation workstation (no authenticated GitHub access), so whether it was closed as completed is **unverified** here. Confirm it on GitHub before treating Catalog QA as a satisfied gate.
