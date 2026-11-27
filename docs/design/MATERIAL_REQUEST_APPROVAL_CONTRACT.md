# Material Request approvals

[Issue #35](https://github.com/BuildPro-Team/BuildPro/issues/35) extends the [Material Request contract](MATERIAL_REQUEST_CONTRACT.md) and [D01/D04](DECISIONS.md). The starting point is [PR #54](https://github.com/BuildPro-Team/BuildPro/pull/54) at `9f87b496f770d1cf37eea8686ea890b9526d927d`. This is a stacked draft for independent API, security and database review by @Ahmad501-ai.

## Approved behavior and first slice

The server decides whether the actor may review a request. An active Manager in the Project's active construction organization has read access under MR-D02. Active Site Engineers and Procurement Officers read only within their current Project memberships. Suppliers and Administrator-only accounts have no general access. The approved #34 clarification gives Manager precedence over Site Engineer for requester writes, including for a request the Manager originally submitted. That correction is tracked upstream. [Issue #34 owner decision](https://github.com/BuildPro-Team/BuildPro/issues/34#issuecomment-7033384249).

| From | Manager action | To |
| --- | --- | --- |
| `PENDING_APPROVAL` | Approve | `APPROVED` |
| `PENDING_APPROVAL` | Reject | `REJECTED` |
| `PENDING_APPROVAL` | Request modification | `MODIFICATION_REQUESTED` |

Approval freezes the demand for future RFQ sourcing under Issue #36. Rejection is terminal. A return lets the eligible originator edit and resubmit under MR-D04. Every Manager outcome contributes one immutable decision. The request content remains frozen throughout the pending review.

The first slice opens a per-Project pending queue by default for Managers on Web and Flutter. It reuses `GET /api/v1/projects/{projectId}/material-requests?status=PENDING_APPROVAL&page=1&pageSize=25` and the current `GET /api/v1/material-requests/{requestId}` detail and ETag. Managers can switch to other statuses. A pending row describes request state only. Final decision eligibility is evaluated separately under the forthcoming command contract.

The Domain method applies the approved transitions and returns the immutable decision value.

## Confirmed integration policies

On 2026-11-27, the integration requester explicitly confirmed all five policies below for the graduation MVP. This confirmation authorizes activation on the dedicated integration branch. Independent technical, security and database review by @Ahmad501-ai remains a merge requirement. The [original review and EF handoff request](https://github.com/BuildPro-Team/BuildPro/pull/58#issuecomment-7067821252) records the proposal history.

| Decision | Confirmed policy | Verification boundary |
| --- | --- | --- |
| Project eligibility | Only an ACTIVE Project can receive a decision. Pending requests in completed Projects remain visible under existing read scope and return a state conflict on decision. | Queue a decision behind an uncommitted Project completion and verify that it rechecks eligibility after the lock clears. |
| Historical self-decisions | Require a different Manager for approve, reject and return if the Manager originally submitted the request, including after role changes. | Give the originator Manager after submit and verify that the transaction denies the decision without mutating state. |
| Reasons | Require a normalized nonblank comment for rejection and return. Keep it optional for approval. Apply the existing 2,000 Unicode-scalar text limit. | Reject blanks and oversized text. Round-trip the normalized reason. |
| History visibility | Expose full history only to Managers of the owning active organization and active Site Engineer originators with current Project membership. Other scoped E/P keep their existing request detail access. Use concealed 404 for history outside its scope. | Check authorized pagination, peer visibility, revoked membership and foreign organization. |
| Database append-only | Give the API runtime role only SELECT and INSERT on the history table, with ownership and schema changes reserved for the migration role. | Run the decision and history queries under a disposable PostgreSQL role with those grants, then verify UPDATE, DELETE and TRUNCATE are denied. Update the existing Docker grant path with the reviewed migration because its general table grants currently include UPDATE and DELETE. |

The Phase 2 mapping is registered only in the isolated test model. It constructor-binds the six immutable fields, uses RESTRICT foreign keys, constrains UUID version and decision vocabulary, and supports history ordering by timestamp and decision ID. EF generates an additive table-and-index diff from the existing model in a fresh disposable database. The shared DbContext, migration sequence and snapshot await ownership and ordering confirmation. The internal transaction and history methods require that the model include the history table. Public HTTP routes and client actions await review and the shared migration.

## Proposed decision API for independent review

| Method | Path under `/api/v1/material-requests/{requestId}` | Input and success |
| --- | --- | --- |
| POST | `/approve` | `DecisionRequest` → 200 existing request detail plus new aggregate ETag |
| POST | `/reject` | Same |
| POST | `/request-modification` | Same |
| GET | `/decisions?page=1&pageSize=25` | 200 paginated `DecisionResponse` rows with existing page metadata |

- DecisionRequest is a UTF-8 `application/json` object capped at 16 KiB. It contains only an optional `comments` string or null. The route selects the outcome. The server supplies request ID, decision ID, actor and UTC time. Unknown or duplicate properties produce 400.
- Use the #34 text convention of trimming boundaries, normalizing empty to null, rejecting NUL and malformed Unicode, and limiting input to 2,000 Unicode scalars. Use `comments` for field-level 422 responses.
- DecisionResponse contains `materialRequestDecisionId`, `materialRequestId`, `decidedByUserId`, `decision`, `comments` and `decidedAt`. IDs are UUIDs, decisions use the three resulting status tokens above, and timestamps are UTC ISO 8601. Apply the proposed history scope above. Page size is 1–100, default 25, using #34 page bounds and stable descending `decidedAt`, then decision ID ordering.
- Require one exact quoted strong parent `If-Match` of the existing `mr-v1` form. Reject wildcard, lists and weak tags. The request row update changes the tag. A separate, no-store history response keeps the existing detail projection and ETag contract compatible with #34 clients. Use no-store and foreground session activity for all operations. Preserve same-origin cookie/CSRF on Web and Auth-owned HTTPS bearer on Flutter.
- Proposed precedence follows #34: 401 authentication, CSRF for cookie writes, 403 role, 404 concealed unknown or foreign resource, 428 missing conditional tag, 400 malformed tag/body, 413 size, 415 media type, 422 invalid comments, 412 stale aggregate, 409 current request/Project state, 503 database unavailable. Re-establish current actor and resource scope during the transaction. Reuse the existing sanitized problem codes. Never replay a business write automatically.

## Proposed persistence and eligibility for independent review

- Reuse #34's READ COMMITTED lock order, `organizations FOR SHARE → users FOR SHARE → projects FOR SHARE → material_requests FOR UPDATE`. Lock ordering matches the existing identity and Project stores. Re-check active identity, Manager role, owning active construction organization and locked request scope. Compare the parent revision before checking Project and request state. Apply the Domain method, update the request and insert the history row in one transaction. Roll back both on failure. Concurrent decisions with the same tag yield one success and one stale revision. Decision writes leave Catalog and request item contents intact.
- Store the six [logical fields](DATA_DICTIONARY.md#15-materialrequestdecision) in `material_request_decisions`, with nullable comments and `timestamptz` at database precision. Index `(material_request_id, decided_at DESC, material_request_decision_id DESC)` for paging. Guard inserts with the decision command. Retain recorded history when deploying forward fixes.
- Coordinate ownership with @Ahmad501-ai before touching the shared DbContext, snapshot, migration sequence, API registration or shared app routing. Place the additive migration after #54 and reconcile with the eventual merge order of #33. Use a forward fix for any applied migration. Connect requester notifications only if an approved integration exists, after the successful business commit.

## Verification and handoff

- First slice checks cover the approved transitions, terminal states, repeated return/resubmit, Manager queue filtering and normal Project reads, and out-of-tenant concealment. The existing #34 migration/model checks establish baseline parity.
- Phase 2 tests exercise the internal store with PostgreSQL, including rehydration, rollback after storage failure or cancellation, simultaneous decisions, decision-versus-submit, revoked and deactivated Managers, and history scope. Before exposing the feature, verify the shared migration and runtime privileges, then test the reviewed REST commands and history through Web and Flutter, including conflict reload, input retention and cancellation. Independent approval, native Android and exact-head required CI are merge gates.
- The first slice can be reverted through its focused commit with no data migration. For the next slice, disabling the command routes preserves recorded decisions and terminal state while any fix is reviewed.

### Phase 3 readiness evidence

- Internal draft DTOs and test-only filter calls exercise the proposed decision contract without controller registration. The shared JSON filter rejects malformed UTF-8 and escaped Unicode before model binding. Web and Flutter draft adapters use the existing authenticated transport and reject stale or mismatched responses. The existing queue and detail stay read-only for Managers.
- PostgreSQL coverage exercises revision isolation across requests, timestamp ties ordered by decision ID, the decision vocabulary constraint, and both foreign keys. The upgrade test installs the draft table over a populated #34 schema, preserves the existing revision and items, and verifies retained history after reapplying the baseline migration set.
- PR #54 ends at `20261119133243_CorrectMaterialRequestQuantityScale`. [PR #55](https://github.com/BuildPro-Team/BuildPro/pull/55) adds `20261119140000_AddSupplierCatalog` from the same earlier main baseline. Its two new tables have no direct DDL collision with the decision table. A read-only merge check found conflicts in the DbContext and Material Catalog reference detector, and both branches update the model snapshot. Reconcile these on the selected integration base and verify migration order, parity and the inbound reference checks together before generating the shared approval migration.


### Phase 4B independent implementation

- React and Flutter have draft decision and history panels exercised through isolated fixtures. Both use the existing authenticated adapters. The Manager panel validates Unicode comments, reloads versioned request details on conflicts and requires a separate submit. While the old revision remains visible after a stale response, submission stays disabled. History replaces the previous page during loading and clears protected data on denial. The authenticated host must key these panels by session and request so navigation or logout cancels pending operations and discards local input.
- The decision body filter requires an unambiguous UTF-8 `application/json` media type. History clients reject malformed Unicode, impossible UTC timestamps and page or resource mismatches. A runtime regression checks that the four draft HTTP routes are absent.
- A local-only EF candidate on the reconciled Phase 4A model at `c502c37` created only the decision table, constraints and indexes. On disposable PostgreSQL 18.6, the candidate passed fresh apply, reapply, EF parity and both populated predecessor paths from #33 and #34. The focused test run also covered restrictive foreign keys, intact history, simultaneous decisions, rollback and the proposed runtime permissions. The production DbContext, migration snapshot, grants, route registration and client activation await the shared ownership handoff and policy review.
