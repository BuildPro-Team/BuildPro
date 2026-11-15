# Task Management contract

**Status:** PRODUCT DECISIONS APPROVED by the project owner on 2026-11-15; **independent technical/security/database review pending**.
**Issue:** [#23](https://github.com/BuildPro-Team/BuildPro/issues/23)
**Implementation:** NOT IMPLEMENTED. Issues [#31](https://github.com/BuildPro-Team/BuildPro/issues/31) and [#32](https://github.com/BuildPro-Team/BuildPro/issues/32) must be completed before implementation; no exception is approved.

This contract records the owner's TM-01 through TM-18 product choices. The owner reports that they were discussed with Alaa, but that report is not an independent approval, GitHub review, or technical sign-off. Alaa must independently review the design, all blocking amendments must be resolved, material changes must receive necessary follow-up review, and explicit independent technical/security/database approval must be recorded before implementation. Actionable amendments alone are not approval.

## 1. Authority and scope

This contract refines the Task portion of the [Data Dictionary](DATA_DICTIONARY.md), [ERD](ERD.puml), [Domain Model](DOMAIN_MODEL.md), [database rules](DATABASE_RULES_AND_CONSTRAINTS.md), [security contract](../architecture/SECURITY_AND_AUTHORIZATION.md), and [API proposal](../architecture/API_CONTRACT_PLAN.md). Existing [Project](PROJECT_MANAGEMENT_CONTRACT.md) and [Material Catalog](MATERIAL_CATALOG_DATABASE_CONTRACT.md) contracts remain authoritative.

The approved logical models remain unchanged:

- `Task`: `task_id`, `project_id`, nullable `assigned_to_user_id`, `title`, `status`, nullable `due_date`.
- `TaskMaterialRequirement`: `task_material_requirement_id`, `task_id`, `material_id`, `required_quantity`, `unit`.

No Task priority, description, activity/history entity, Task deletion, standalone Unit entity, automatic unit conversion, or Material Request implementation is introduced.

## 2. Owner-approved decisions

| ID | Product decision | Technical approval state |
|---|---|---|
| TM-01 | `NOT_STARTED -> IN_PROGRESS -> COMPLETED`; no skip, backward transition, or reopen; completed Tasks are immutable | Pending independent review |
| TM-02 | Repeated current-version state command returns `409`; stale valid Task ETag returns `412` first; no automatic replay | Pending independent review |
| TM-03 | Authorized Manager creates Tasks; changes title/due date/assignee; reassigns; starts/completes; creates requirements and changes quantity | Pending independent review |
| TM-04 | Assigned Site Engineer starts/completes own Task, creates requirements and changes quantity only; no rename, due-date/assignee change, requirement deletion, or Material replacement | Pending independent review |
| TM-05 | Assignee is an active current `SITE_ENGINEER` ProjectMember in the active owning construction organization; Task may initially be unassigned | Pending independent review |
| TM-06 | Manager may reassign `NOT_STARTED` or `IN_PROGRESS`; an in-progress Task cannot be left without an eligible assignee | Pending independent review |
| TM-07 | Unfinished Tasks block Project completion without changing the existing Project completion request/revision contract | Pending independent review |
| TM-08 | A member assigned to a nonterminal Task cannot be removed until explicit reassignment | Pending independent review |
| TM-09 | Historical Material immutability is retained: requirement Material is immutable and requirements cannot be deleted in MVP | Pending independent review |
| TM-10 | Server snapshots `Material.DefaultUnit`; clients cannot override it | Pending independent review |
| TM-11 | Unique requirement per `(task_id, material_id)` | Pending independent review |
| TM-12 | PostgreSQL unconstrained `numeric` with explicit finite/positive/integer/fractional checks; no typmod rounding | Pending database review and PostgreSQL proof |
| TM-13 | Quantity is an invariant ASCII decimal JSON string; no exponent, NaN, Infinity, rounding, or binary float | Pending cross-client/API review |
| TM-14 | Strong resource-bound ETags; Task detail and requirement list supply current tags; conditional mutations require exact `If-Match` | Pending security/API review |
| TM-15 | Title: required canonical boundary-trimmed text, maximum 200 Unicode scalars; reject invalid Unicode, NUL and approved prohibited controls | Pending Unicode/DB review |
| TM-16 | Nullable date-only due date; past dates are valid and displayed as overdue | Pending client/API review |
| TM-17 | Preserve body `expectedProjectRevision` and existing Project stale-completion response behavior | Pending compatibility review |
| TM-18 | Complete #31 and #32 before Task implementation; no exception approved | Gate active |

## 3. Lifecycle and mutability

| Current state | Operation | Result |
|---|---|---|
| `NOT_STARTED` | start with eligible assignee | `IN_PROGRESS` |
| `NOT_STARTED` | complete | `409 TASK_INVALID_TRANSITION` |
| `IN_PROGRESS` | complete with currently eligible assignee | `COMPLETED` |
| `IN_PROGRESS` | start with current ETag | `409 TASK_ALREADY_IN_PROGRESS` |
| `COMPLETED` | start/complete | `409 TASK_ALREADY_COMPLETED` |
| `COMPLETED` | Task or requirement mutation | `409 TASK_IMMUTABLE` |

Status changes use named commands, never an arbitrary status PATCH. A normalized metadata/quantity no-op preserves the effective ETag and performs no SQL update where supported.

**Project lifecycle invariant (review clarification pending independent approval):** All Task and TaskMaterialRequirement business writes require that their owning Project is still `ACTIVE` **inside the same transaction after locking the Project**. This applies to Task creation, Task PATCH, Task start/complete, requirement creation and quantity PATCH. A `COMPLETED` Project remains readable by currently authorized actors, but is immutable for these writes even if an individual Task was formerly editable. Return sanitized `409 PROJECT_COMPLETED` for a currently authorized request with a current Task/requirement ETag that is otherwise valid; a stale valid resource ETag is evaluated first and returns `412` as required by TM-02. This narrows behavior to the approved [Project completion contract](PROJECT_MANAGEMENT_CONTRACT.md); do not reopen Projects, alter completed Task history or block separate authorized ProjectMember administration.

## 4. Authorization matrix

`M` means an active Manager in the owning active construction organization. `E` and `P` require current Project membership. `Assigned E` additionally means the Task's current eligible assignee. Supplier and administrator-only roles receive no implicit Project/Task access.

| Operation | M | Assigned E | Other member E | Member P | S / A-only |
|---|---:|---:|---:|---:|---:|
| List/view Project Tasks and requirements | Yes | Yes | Yes | Yes | No |
| Create Task | Yes | No | No | No | No |
| Change title or due date | Yes, mutable Task | No | No | No | No |
| Assign/reassign | Yes, eligibility required | No | No | No | No |
| Start/complete | Yes, current assignee eligibility required for both commands | Own Task, while currently eligible | No | No | No |
| Create requirement | Yes | Own mutable Task | No | No | No |
| Change `requiredQuantity` | Yes | Own mutable Task | No | No | No |
| Change requirement `materialId` | No | No | No | No | No |
| Delete requirement | No | No | No | No | No |

All checks use current backend-authoritative identity, active organization/user status, effective roles, Project scope, membership, assignment and Task state. Client role projection is UX only.

## 5. Assignment, membership and Project completion

- Starting **and completing** require a currently eligible assignee, regardless of whether M or the assigned E issues the command. Completion of an `IN_PROGRESS` Task must reject without mutation if the assigned user has lost active user status, the current `SITE_ENGINEER` role, current Project membership, owning organization eligibility, or any other required assignee eligibility.
- Manager authority does not make a Manager assignable.
- Role revocation, deactivation or membership loss removes action permission immediately but never silently rewrites assignment history.
- An authorized Manager must explicitly reassign an ineligible nonterminal assignment to a currently eligible Site Engineer before completion can succeed. Rejection and reassignment preserve the prior assignee's historical identity; no automatic nulling or rewriting of assignment history. Preserve existing conditional ETag, current-state revalidation and concurrency/locking semantics.
- Completed assignment is immutable historical identity.
- Removing a member assigned to a nonterminal Task returns `409`; completed assignments do not block membership administration.
- Existing membership administration after Project completion remains available.
- Under the existing Organization → affected Users → Project locking order, every Task/requirement write must acquire the Project row lock and recheck `Project.status == ACTIVE` **after acquiring it**, not rely on an earlier preflight read. Completion and Task writers must serialize on that row. If Project completion commits first, the later Task write fails with a sanitized state conflict without mutation; if a legitimate Task create commits first, completion detects the unfinished Task and fails without changing the Project. The same requirement holds for Task metadata/status and requirement create/quantity updates. Read-only scoped Task/requirement access to a completed Project continues. Membership add/remove remains governed by the existing Project-member rules; assigned unfinished Task removal guards still apply.

Project completion retains its existing request body and behavior:

```json
{ "expectedProjectRevision": "p-v1..." }
```

Within the existing Project transaction, validate the current Project revision before checking unfinished Tasks. A stale completion revision retains `409 PROJECT_VERSION_CONFLICT`; an otherwise valid completion with unfinished Tasks returns `409 PROJECT_HAS_UNFINISHED_TASKS`.

## 6. Requirement, quantity and unit contract

Creation accepts `materialId` and `requiredQuantity`. The server reads and stores the selected Material's current `DefaultUnit`. The stored `materialId` and `unit` are immutable. Only `requiredQuantity` can be patched while the Task is mutable. There is no DELETE endpoint.

The immutable Material reference intentionally preserves the Catalog's once-referenced policy. An incorrectly selected Material cannot be removed or replaced through the MVP API; correcting it requires a future explicitly approved workflow, not direct SQL or an invented history entity.

Quantity transport is a JSON **string**, not a JSON number. The proposed exact ASCII lexical grammar for the technical reviewer to ratify is `^(?:0|[1-9][0-9]{0,14})(?:\.[0-9]{1,3})?# Task Management contract

**Status:** PRODUCT DECISIONS APPROVED by the project owner on 2026-11-15; **independent technical/security/database review pending**.
**Issue:** [#23](https://github.com/BuildPro-Team/BuildPro/issues/23)
**Implementation:** NOT IMPLEMENTED. Issues [#31](https://github.com/BuildPro-Team/BuildPro/issues/31) and [#32](https://github.com/BuildPro-Team/BuildPro/issues/32) must be completed before implementation; no exception is approved.

This contract records the owner's TM-01 through TM-18 product choices. The owner reports that they were discussed with Alaa, but that report is not an independent approval, GitHub review, or technical sign-off. Alaa must independently review the design, all blocking amendments must be resolved, material changes must receive necessary follow-up review, and explicit independent technical/security/database approval must be recorded before implementation. Actionable amendments alone are not approval.

## 1. Authority and scope

This contract refines the Task portion of the [Data Dictionary](DATA_DICTIONARY.md), [ERD](ERD.puml), [Domain Model](DOMAIN_MODEL.md), [database rules](DATABASE_RULES_AND_CONSTRAINTS.md), [security contract](../architecture/SECURITY_AND_AUTHORIZATION.md), and [API proposal](../architecture/API_CONTRACT_PLAN.md). Existing [Project](PROJECT_MANAGEMENT_CONTRACT.md) and [Material Catalog](MATERIAL_CATALOG_DATABASE_CONTRACT.md) contracts remain authoritative.

The approved logical models remain unchanged:

- `Task`: `task_id`, `project_id`, nullable `assigned_to_user_id`, `title`, `status`, nullable `due_date`.
- `TaskMaterialRequirement`: `task_material_requirement_id`, `task_id`, `material_id`, `required_quantity`, `unit`.

No Task priority, description, activity/history entity, Task deletion, standalone Unit entity, automatic unit conversion, or Material Request implementation is introduced.

## 2. Owner-approved decisions

| ID | Product decision | Technical approval state |
|---|---|---|
| TM-01 | `NOT_STARTED -> IN_PROGRESS -> COMPLETED`; no skip, backward transition, or reopen; completed Tasks are immutable | Pending independent review |
| TM-02 | Repeated current-version state command returns `409`; stale valid Task ETag returns `412` first; no automatic replay | Pending independent review |
| TM-03 | Authorized Manager creates Tasks; changes title/due date/assignee; reassigns; starts/completes; creates requirements and changes quantity | Pending independent review |
| TM-04 | Assigned Site Engineer starts/completes own Task, creates requirements and changes quantity only; no rename, due-date/assignee change, requirement deletion, or Material replacement | Pending independent review |
| TM-05 | Assignee is an active current `SITE_ENGINEER` ProjectMember in the active owning construction organization; Task may initially be unassigned | Pending independent review |
| TM-06 | Manager may reassign `NOT_STARTED` or `IN_PROGRESS`; an in-progress Task cannot be left without an eligible assignee | Pending independent review |
| TM-07 | Unfinished Tasks block Project completion without changing the existing Project completion request/revision contract | Pending independent review |
| TM-08 | A member assigned to a nonterminal Task cannot be removed until explicit reassignment | Pending independent review |
| TM-09 | Historical Material immutability is retained: requirement Material is immutable and requirements cannot be deleted in MVP | Pending independent review |
| TM-10 | Server snapshots `Material.DefaultUnit`; clients cannot override it | Pending independent review |
| TM-11 | Unique requirement per `(task_id, material_id)` | Pending independent review |
| TM-12 | PostgreSQL unconstrained `numeric` with explicit finite/positive/integer/fractional checks; no typmod rounding | Pending database review and PostgreSQL proof |
| TM-13 | Quantity is an invariant ASCII decimal JSON string; no exponent, NaN, Infinity, rounding, or binary float | Pending cross-client/API review |
| TM-14 | Strong resource-bound ETags; Task detail and requirement list supply current tags; conditional mutations require exact `If-Match` | Pending security/API review |
| TM-15 | Title: required canonical boundary-trimmed text, maximum 200 Unicode scalars; reject invalid Unicode, NUL and approved prohibited controls | Pending Unicode/DB review |
| TM-16 | Nullable date-only due date; past dates are valid and displayed as overdue | Pending client/API review |
| TM-17 | Preserve body `expectedProjectRevision` and existing Project stale-completion response behavior | Pending compatibility review |
| TM-18 | Complete #31 and #32 before Task implementation; no exception approved | Gate active |

## 3. Lifecycle and mutability

| Current state | Operation | Result |
|---|---|---|
| `NOT_STARTED` | start with eligible assignee | `IN_PROGRESS` |
| `NOT_STARTED` | complete | `409 TASK_INVALID_TRANSITION` |
| `IN_PROGRESS` | complete with currently eligible assignee | `COMPLETED` |
| `IN_PROGRESS` | start with current ETag | `409 TASK_ALREADY_IN_PROGRESS` |
| `COMPLETED` | start/complete | `409 TASK_ALREADY_COMPLETED` |
| `COMPLETED` | Task or requirement mutation | `409 TASK_IMMUTABLE` |

Status changes use named commands, never an arbitrary status PATCH. A normalized metadata/quantity no-op preserves the effective ETag and performs no SQL update where supported.

**Project lifecycle invariant (review clarification pending independent approval):** All Task and TaskMaterialRequirement business writes require that their owning Project is still `ACTIVE` **inside the same transaction after locking the Project**. This applies to Task creation, Task PATCH, Task start/complete, requirement creation and quantity PATCH. A `COMPLETED` Project remains readable by currently authorized actors, but is immutable for these writes even if an individual Task was formerly editable. Return sanitized `409 PROJECT_COMPLETED` for a currently authorized request with a current Task/requirement ETag that is otherwise valid; a stale valid resource ETag is evaluated first and returns `412` as required by TM-02. This narrows behavior to the approved [Project completion contract](PROJECT_MANAGEMENT_CONTRACT.md); do not reopen Projects, alter completed Task history or block separate authorized ProjectMember administration.

## 4. Authorization matrix

`M` means an active Manager in the owning active construction organization. `E` and `P` require current Project membership. `Assigned E` additionally means the Task's current eligible assignee. Supplier and administrator-only roles receive no implicit Project/Task access.

| Operation | M | Assigned E | Other member E | Member P | S / A-only |
|---|---:|---:|---:|---:|---:|
| List/view Project Tasks and requirements | Yes | Yes | Yes | Yes | No |
| Create Task | Yes | No | No | No | No |
| Change title or due date | Yes, mutable Task | No | No | No | No |
| Assign/reassign | Yes, eligibility required | No | No | No | No |
| Start/complete | Yes, current assignee eligibility required for both commands | Own Task, while currently eligible | No | No | No |
| Create requirement | Yes | Own mutable Task | No | No | No |
| Change `requiredQuantity` | Yes | Own mutable Task | No | No | No |
| Change requirement `materialId` | No | No | No | No | No |
| Delete requirement | No | No | No | No | No |

All checks use current backend-authoritative identity, active organization/user status, effective roles, Project scope, membership, assignment and Task state. Client role projection is UX only.

## 5. Assignment, membership and Project completion

- Starting **and completing** require a currently eligible assignee, regardless of whether M or the assigned E issues the command. Completion of an `IN_PROGRESS` Task must reject without mutation if the assigned user has lost active user status, the current `SITE_ENGINEER` role, current Project membership, owning organization eligibility, or any other required assignee eligibility.
- Manager authority does not make a Manager assignable.
- Role revocation, deactivation or membership loss removes action permission immediately but never silently rewrites assignment history.
- An authorized Manager must explicitly reassign an ineligible nonterminal assignment to a currently eligible Site Engineer before completion can succeed. Rejection and reassignment preserve the prior assignee's historical identity; no automatic nulling or rewriting of assignment history. Preserve existing conditional ETag, current-state revalidation and concurrency/locking semantics.
- Completed assignment is immutable historical identity.
- Removing a member assigned to a nonterminal Task returns `409`; completed assignments do not block membership administration.
- Existing membership administration after Project completion remains available.
- Under the existing Organization → affected Users → Project locking order, every Task/requirement write must acquire the Project row lock and recheck `Project.status == ACTIVE` **after acquiring it**, not rely on an earlier preflight read. Completion and Task writers must serialize on that row. If Project completion commits first, the later Task write fails with a sanitized state conflict without mutation; if a legitimate Task create commits first, completion detects the unfinished Task and fails without changing the Project. The same requirement holds for Task metadata/status and requirement create/quantity updates. Read-only scoped Task/requirement access to a completed Project continues. Membership add/remove remains governed by the existing Project-member rules; assigned unfinished Task removal guards still apply.

Project completion retains its existing request body and behavior:

```json
{ "expectedProjectRevision": "p-v1..." }
```

Within the existing Project transaction, validate the current Project revision before checking unfinished Tasks. A stale completion revision retains `409 PROJECT_VERSION_CONFLICT`; an otherwise valid completion with unfinished Tasks returns `409 PROJECT_HAS_UNFINISHED_TASKS`.

## 6. Requirement, quantity and unit contract

Creation accepts `materialId` and `requiredQuantity`. The server reads and stores the selected Material's current `DefaultUnit`. The stored `materialId` and `unit` are immutable. Only `requiredQuantity` can be patched while the Task is mutable. There is no DELETE endpoint.

The immutable Material reference intentionally preserves the Catalog's once-referenced policy. An incorrectly selected Material cannot be removed or replaced through the MVP API; correcting it requires a future explicitly approved workflow, not direct SQL or an invented history entity.

 plus a strictly-positive numeric-value check; at most fifteen integer digits and three fractional digits, with no sign, leading zeros in multi-digit integer part, leading decimal point, exponent, NaN, Infinity, binary floating-point conversion, or rounding. Examples: `"1"`, `"0.125"`, `"250.500"`, `"100000000000000"` are valid; `"0"`, `"0.000"`, `"00.5"`, `"01"`, `".5"`, `"1."`, `"1.2345"`, `"1e3"` and any JSON number are invalid. Trailing fractional zeros are allowed and must not cause rounding; numerical equivalence across `"1"`, `"1.0"` and `"1.000"` does not cause an update when the persisted value is unchanged. This grammar is a review-ready technical clarification, **not an independently approved API/DB implementation**; apply identically to Backend, React and Flutter after approval. PostgreSQL uses unconstrained `numeric`, not `numeric(18,3)`, with explicitly named checks equivalent to:

```sql
required_quantity > 0
AND required_quantity < 'Infinity'::numeric
AND required_quantity < 1000000000000000
AND required_quantity = trunc(required_quantity, 3)
```

The API must validate lexical form separately because PostgreSQL numeric constraints cannot recover the original JSON spelling after conversion. Reject original inputs beyond 15 integer or three fractional digits *before* any rounding/conversion; do not canonicalize an invalid string into a valid one. Exact PostgreSQL 18 behavior remains an implementation acceptance test, not a passed claim in this document.

**Title Unicode validation clarification:** Use the exact canonical boundary trim and prohibited-control rules already approved for `Project.name` in [Project Management contract §2](PROJECT_MANAGEMENT_CONTRACT.md): trim only U+0009–000D, U+0020, U+0085, U+00A0, U+1680, U+2000–200A, U+2028–2029, U+202F, U+205F and U+3000 at the boundaries; require 1–200 valid Unicode scalar values after trimming; reject malformed UTF-16/surrogates, U+0000, remaining U+0001–U+001F and U+007F–U+009F anywhere. Preserve internal whitespace, case and canonical composition (no NFC/NFKC normalization); U+FEFF is not in the trim set. The Database and clients must match this behavior. This reuses an existing approved boundary policy rather than introducing a new text-validation regime.

## 7. Proposed API and DTO contract

```text
GET    /api/v1/projects/{projectId}/tasks
POST   /api/v1/projects/{projectId}/tasks
GET    /api/v1/tasks/{taskId}
PATCH  /api/v1/tasks/{taskId}
POST   /api/v1/tasks/{taskId}/start
POST   /api/v1/tasks/{taskId}/complete
GET    /api/v1/tasks/{taskId}/material-requirements
POST   /api/v1/tasks/{taskId}/material-requirements
PATCH  /api/v1/task-material-requirements/{requirementId}
```

There is no Task DELETE, requirement DELETE, requirement detail, or Material replacement operation.

- Task create: `title`, optional `assignedToUserId`, optional `dueDate`.
- Task PATCH: presence-tracked optional `title`, `assignedToUserId`, `dueDate`; status is excluded. Explicit null clears only nullable fields when state permits.
- Requirement create: `materialId`, `requiredQuantity`; `unit` is server-derived.
- Requirement PATCH: presence-tracked `requiredQuantity` only; null is invalid.
- Unknown and duplicate JSON properties are rejected.

Task detail and successful Task writes return a strong Task ETag. Requirement list items include their complete quoted strong ETag; create/quantity-update responses return the current requirement ETag. Task PATCH/start/complete and requirement quantity PATCH require exactly one matching strong `If-Match`. No raw `xmin` is exposed and no business write is retried automatically.

## 8. Errors and evaluation order

Evaluate authentication, request syntax/content, broad role, scoped resource concealment, current actor/resource revalidation, revision, then business state. A valid stale Task/requirement ETag therefore returns `412` before a Task-state conflict. Project completion remains the existing body-revision `409` compatibility exception.

| Condition | HTTP |
|---|---:|
| Malformed JSON/query/conditional header | 400 |
| Invalid/expired authentication | 401 |
| Authenticated role cannot perform operation | 403 |
| Missing or concealed cross-scope resource | 404 |
| Transition, duplicate, member-removal or unfinished-Task conflict | 409 |
| Stale Task/requirement ETag | 412 |
| Body too large | 413 |
| Unsupported content type | 415 |
| Domain field validation | 422 |
| Missing required `If-Match` | 428 |
| Database unavailable or fail-closed reference coverage error | 503 |

ProblemDetails remain sanitized and contain stable machine codes without SQL, constraint internals, tokens or tenant data.

## 9. PostgreSQL and transaction requirements

Proposed tables are `tasks` and `task_material_requirements`, with UUID primary keys generated by the application, RESTRICT FKs, unique `(task_id, material_id)`, explicit quantity/Unicode checks and metadata-only shadow `xmin` mappings. No migration may be generated before the dependency and technical-review gates pass.

Compatible business lock order:

```text
Organization FOR SHARE
-> affected Users FOR SHARE in UUID order
-> Project FOR UPDATE
-> affected Tasks FOR UPDATE in UUID order
-> affected Requirements FOR UPDATE in UUID order
-> affected Materials FOR KEY SHARE in UUID order
```

Project completion locks Project before inspecting Tasks. Task creation, Task metadata/status writes and TaskMaterialRequirement writes also lock Project and verify `ACTIVE` within their transaction before mutation, using the same Project row to serialize with completion. Material Catalog updates retain Category then Material `FOR UPDATE`. Requirement creation locks the referenced Material `FOR KEY SHARE` before insertion. No automatic retry is permitted.

The Catalog reference detector must recognize the exact expected Task requirement FK structurally (schema/table/source column/target/delete behavior), query it transactionally, and remain fail-closed for every unsupported inbound Material FK. Requirement retention ensures the historical Material and category protections remain observable.

## 10. Acceptance tests required before implementation can be accepted

| Layer | Mandatory evidence |
|---|---|
| Domain/Application | all transitions; completed immutability; assignment/role/member changes; completion rejected without mutation for revoked `SITE_ENGINEER` role, lost Project membership, inactive user or otherwise ineligible assignee (for both Manager and assigned E callers); authorized Manager reassignment to eligible E followed by successful completion; historical assignment identity preserved; title Unicode; due-date/null semantics; atomic/no-op quantity updates |
| PostgreSQL 18 | fresh/upgrade/reapply/model parity; no physical `xmin`; FK/unique/check behavior; decimal boundaries including NaN/Infinity/excess scale; exact detector metadata; unknown-FK fail-closed behavior |
| Concurrency | Both orders of Project completion vs Task create/update/start/complete and requirement create/quantity PATCH; completed-Project writes rejected with no mutation, completed-Project reads and membership administration preserved; member removal vs reassignment; eligibility revocation racing with either actor's completion; duplicate requirement creation; Catalog update vs requirement insertion; rejected/stale completion preserves data/revision and issues no update; reassignment and successful completion honor existing lock/ETag rules |
| API/Security | every role/action pair; cross-tenant/Project concealment; CSRF cookie and native bearer flows; `400/401/403/404/409/412/413/415/422/428/503`; OpenAPI and sanitized errors |
| React | real scoped lists/forms; read-only roles; ETag conflicts; expiry/revocation/cancellation; accessibility and real trusted-HTTPS API evidence |
| Flutter | auth-owned bearer transport; equivalent approved flows; lifecycle cancellation; widget/adapter tests and real trusted-HTTPS Android evidence |
| Regression | Authentication, Project Management and Material Catalog suites remain green on the exact reviewed head |

## 11. Limitations, exclusions and approval gate

- Incorrect Material selection cannot be deleted or replaced in MVP.
- No Task deletion, reopening, priority, activity history, unit conversion, offline write synchronization or Material Request flow.
- Product decisions do not prove technical safety or implementation.
- No Task code, migration, API or client work may begin until #31 and #32 are complete, Alaa has independently reviewed the design, all blocking amendments are resolved, material changes receive necessary follow-up review, and explicit independent technical/security/database approval is recorded. Receiving actionable amendments does not satisfy this gate. Documentation review or merge does not authorize Task implementation.
- After approval, implementation starts only from freshly verified `main`, with one coordinated migration owner and exact-head CI/human review before any human-performed merge.

## 12. Proposed Issue #23 scope reconciliation

Issue #23 retains historical draft wording that mentions requirement DELETE, removal and editable Material selection. TM-04 and TM-09 supersede those proposed operations, but the Issue body must not be changed or its implementation checkboxes marked complete without the normal human review of this contract.

After that review, make only these Issue-body amendments:

1. In the suggested route list, replace `PATCH/DELETE /api/v1/task-material-requirements/{requirementId}` with `PATCH /api/v1/task-material-requirements/{requirementId}` and state that PATCH accepts `requiredQuantity` only.
2. Replace “Implement TaskMaterialRequirement addition/edit/removal and material selection only where approved” with: “Implement authorized TaskMaterialRequirement creation and `requiredQuantity` update. Material is selected only at creation; `materialId` and the server-derived `unit` are immutable, and requirement deletion is excluded from the MVP.”
3. Keep all acceptance checkboxes incomplete until Backend, PostgreSQL, React, Flutter and real-HTTPS acceptance evidence actually exists.
