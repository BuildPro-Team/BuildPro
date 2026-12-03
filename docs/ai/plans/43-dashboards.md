# Issue #43 Dashboards MVP

[Issue #43](https://github.com/BuildPro-Team/BuildPro/issues/43) starts at [PR #65](https://github.com/BuildPro-Team/BuildPro/pull/65) commit `08210b642f425afad95212b5d57e60936858a18a`. The requester confirmed the following KPI policies on 2026-11-28.

| View | Current resource scope | KPI definitions |
| --- | --- | --- |
| Manager | All projects in the active buyer organization | Active and completed projects, pending approvals in active projects submitted by another user, approved requests, open RFQs, orders awaiting fulfillment, dispatched shipments and overdue shipments |
| Procurement Officer | Current buyer Project memberships | Approved requests, draft and open RFQs, submitted quotations on issued RFQs, issued orders and orders awaiting fulfillment |
| Site Engineer | Current buyer Project memberships | Active and completed projects, requests across all five current states and delivered shipment lines without a confirmed receipt |
| Supplier | Own invitations and quotations with an active profile. Own issued orders and shipments in the active Supplier organization even with an inactive profile. | Issued invitations and open invitations, draft and submitted quotations on those issued invitations, issued orders and shipments in each of the three current states |

An open RFQ is issued with a response deadline strictly after the snapshot time. An approved request remains counted after sourcing. An issued order awaits fulfillment when any line has less accepted quantity than ordered. A preparing or dispatched shipment is overdue when its expected date precedes the current UTC date. Count all readable completed Project history except where an individual KPI requires an active Project. Multi-role users may select an eligible view. Manager is the first default, and narrower views continue to require Project membership.

## Plan and acceptance

1. Publish `GET /api/v1/dashboard?role=ROLE_CODE` with a role code, named nonnegative integer counts and a preview of up to five role-specific authorized records. The exact requested role must still be present in PostgreSQL, and its organization and user must be active. Reject unsupported input, enforce existing HTTPS sessions and send no-store responses.
2. Reuse Project and Supplier RFQ scope queries in the Infrastructure read adapter. Compute counts in PostgreSQL within one repeatable-read snapshot. Reuse existing purchase and delivery semantics. The read model needs no schema, migration or Domain changes. Omit amounts, analytics storage and Issue #23 Task metrics.
3. Use the existing React private navigation and Flutter account entry. Show role selection, label definitions, refresh, loading, empty and failure states. Use resource previews and links to existing modules, which reauthorize each navigation.
4. Test all roles, tenant and membership isolation, Supplier invitation loss and inactive-profile ownership, deadline and expected-date boundaries, partial/final receipts, API transport and response handling in both clients. Verify fresh PostgreSQL and model parity, browser behavior and trusted HTTPS against synthetic transactions. Record native Android, CI and independent review separately.
5. The feature worktree owns its API registration and navigation edits. Roll back by reverting the feature commit. No data rollback is required. Publish a Draft PR stacked on the verified `codex/42-notifications` branch.

[Implementation contract, verification and Knowledge Pack](../../implementation/DASHBOARDS_MVP.md).
