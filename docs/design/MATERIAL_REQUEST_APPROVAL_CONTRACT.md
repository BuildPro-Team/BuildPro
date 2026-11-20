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

The Domain method applies the approved transitions and returns the immutable decision value. Public decision commands, the history API and persistence await the review decisions below.

## Proposed decision API for independent review

| Method | Path under `/api/v1/material-requests/{requestId}` | Input and success |
| --- | --- | --- |
| POST | `/approve` | `DecisionRequest` → 200 existing request detail plus new aggregate ETag |
| POST | `/reject` | Same |
| POST | `/request-modification` | Same |
| GET | `/decisions?page=1&pageSize=25` | 200 paginated `DecisionResponse` rows with existing page metadata |

- DecisionRequest is a UTF-8 `application/json` object capped at 16 KiB. It contains only an optional `comments` string or null. The route selects the outcome. The server supplies request ID, decision ID, actor and UTC time. Unknown or duplicate properties produce 400.
- Proposed comment rule uses the #34 text convention of trimming boundaries, normalizing empty to null, rejecting NUL and malformed Unicode, and limiting input to 2,000 Unicode scalars. Confirm whether rejection or return requires a nonblank reason. Use `comments` for field-level 422 responses.
- DecisionResponse contains `materialRequestDecisionId`, `materialRequestId`, `decidedByUserId`, `decision`, `comments` and `decidedAt`. IDs are UUIDs, decisions use the three resulting status tokens above, and timestamps are UTC ISO 8601. Proposed visibility follows the existing detail scope, including currently eligible originators. Confirm whether non-originator E/P readers may also see actor IDs and comments. Page size is 1–100, default 25, using #34 page bounds and stable descending `decidedAt`, then decision ID ordering.
- Require one exact quoted strong parent `If-Match` of the existing `mr-v1` form. Reject wildcard, lists and weak tags. The request row update changes the tag. A separate, no-store history response keeps the existing detail projection and ETag contract compatible with #34 clients. Use no-store and foreground session activity for all operations. Preserve same-origin cookie/CSRF on Web and Auth-owned HTTPS bearer on Flutter.
- Proposed precedence follows #34: 401 authentication, CSRF for cookie writes, 403 role, 404 concealed unknown or foreign resource, 428 missing conditional tag, 400 malformed tag/body, 413 size, 415 media type, 422 invalid comments, 412 stale aggregate, 409 current request/Project state, 503 database unavailable. Re-establish current actor and resource scope during the transaction. Reuse the existing sanitized problem codes. Never replay a business write automatically.

## Proposed persistence and eligibility for independent review

- Use #34's READ COMMITTED lock order, `organizations FOR SHARE → users FOR SHARE → projects FOR SHARE → material_requests FOR UPDATE`. Confirm that identity role changes and Project changes serialize against the same locks. Re-check active identity, Manager role, owning active construction organization and current Project eligibility under lock, then recompute the parent revision, apply the Domain method, update the request and insert the history row in one transaction. On failure, roll back both. Concurrent decisions with the same tag yield one success and one stale revision. No Catalog lock is needed since decisions leave item contents intact.
- Propose requiring an ACTIVE Project for decisions, consistent with #34 requester writes. Confirm behavior for requests still pending when a Project completes and whether a Manager can decide a request they submitted before acquiring the Manager role. MR-D02's role precedence clarification does not resolve either decision. Do not expose protected writes until these rules and the comment policy are settled.
- Use the six [logical fields](DATA_DICTIONARY.md#15-materialrequestdecision) in `material_request_decisions`. Proposed mapping uses UUIDv7 PK, two RESTRICT FKs to the request and user, a check-constrained decision token, nullable comments, and `timestamptz` at database precision. Index `(material_request_id, decided_at, material_request_decision_id)` for paging. Expose inserts only through the guarded command. Review whether append-only enforcement also requires a dedicated database privilege or trigger for the application role. Do not backfill or overwrite history.
- Coordinate ownership with @Ahmad501-ai before touching the shared DbContext, snapshot, migration sequence, API registration or shared app routing. Place the additive migration after #54 and reconcile with the eventual merge order of #33. Use a forward fix for any applied migration. Connect requester notifications only if an approved integration exists, after the successful business commit.

## Verification and handoff

- First slice checks cover the approved transitions, terminal states, repeated return/resubmit, Manager queue filtering and normal Project reads, and out-of-tenant concealment. The existing #34 migration/model checks establish baseline parity.
- Next slice needs PostgreSQL 18 tests for both successful and rolled-back transitions, duplicate decisions, role revocation during the lock sequence, scope negatives, and fresh/upgrade/reapply. Web and Flutter need history and decision UI with conflict reload, input retention and cancellation, plus real trusted HTTPS user flows. Independent approval, native Android and exact-head required CI are merge gates.
- The first slice can be reverted through its focused commit with no data migration. For the next slice, disabling the command routes preserves recorded decisions and terminal state while any fix is reviewed.
