# Material Request approvals

[Issue #35](https://github.com/BuildPro-Team/BuildPro/issues/35) is implemented on the graduation integration branch. The requester confirmed all five [integration policies](../design/MATERIAL_REQUEST_APPROVAL_CONTRACT.md#confirmed-integration-policies) on 2026-11-27. Independent review and merge acceptance remain pending.

| Defense question | Implementation |
| --- | --- |
| Who can decide a request? | An active Manager in the owning active construction organization can decide another user's pending request on an ACTIVE Project. Manager takes precedence over Site Engineer for requester writes. The store rechecks authorization while holding the relevant locks. |
| How are duplicate decisions prevented? | The Manager sends the strong aggregate ETag in `If-Match`. The store locks the parent request, compares the revision and commits the status and one immutable history row in the same transaction. Concurrent commands with the same tag can commit at most once. |
| What happens after each outcome? | Approval freezes the request for later RFQ sourcing. Rejection is terminal. A modification request lets the current, eligible Site Engineer originator edit and resubmit. Rejection and modification require a normalized reason. |
| Who can see decision history? | Managers in the owning active organization and active Site Engineer originators with current Project membership can read the paginated history. The database runtime role has `SELECT` and `INSERT` on the decision table. Rolling back the approval migration requires an empty decision table. |
| How do the clients handle failures? | React uses the existing same-origin cookie and CSRF transport. Flutter uses the Auth-owned HTTPS bearer transport. Both refresh after stale decisions, preserve input for deliberate retry and clear private state on access loss or session change. |

The migration follows the original Material Request and Supplier Catalog migrations. See the [approval contract](../design/MATERIAL_REQUEST_APPROVAL_CONTRACT.md) for exact routes, request bodies, transaction order and history fields. Task linkage, RFQ sourcing and requester notifications remain governed by their existing module dependencies. Native Android HTTPS and Keystore verification, independent review and required exact-head CI remain merge gates.
