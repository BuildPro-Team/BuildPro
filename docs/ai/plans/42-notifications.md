# Issue #42 Notifications MVP

[Issue #42](https://github.com/BuildPro-Team/BuildPro/issues/42) builds on [PR #64](https://github.com/BuildPro-Team/BuildPro/pull/64) at `b7d9da15307307c3d2bb2f3fa2944f3787aaa595`. The requester confirmed the event matrix, resource links, retention and message retries on 2026-11-28. See the [Notification dictionary](../../design/DATA_DICTIONARY.md#30-notification), [ERD](../../design/ERD.puml), [MSG-05–MSG-06](../../design/DATABASE_RULES_AND_CONSTRAINTS.md#11-messaging-and-notifications) and [module scope](../../analysis/MODULES.md#13-notification-system).

| Committed operation | Recipients |
| --- | --- |
| Material Request submit or resubmit | Active Managers in the owning buyer organization |
| Approve, reject or return a Material Request | Requester with current Material Request read access |
| RFQ issue | Active Supplier users in each invited organization with an active Supplier profile |
| Quotation submit | Procurement Officers assigned to the RFQ Project |
| PO issue | Active Supplier users in the selected organization |
| Shipment dispatch or arrival | Buyer Managers and assigned Procurement Officers and Site Engineers |
| Confirm one delivery line receipt | Buyer Managers, assigned Procurement Officers and Supplier users on the issued order |
| Send message | Other fixed conversation participants with current context access |

Each event excludes its actor, filters for active users and organizations, and produces at most one row per eligible recipient. Existing resource policies determine all buyer and Supplier access. A later revocation blocks navigation. The inbox retains generic event text and read state with no automatic purge.

## Implementation and acceptance

1. Keep the six Notification fields. Add one technical table for typed resource and recipient/event uniqueness. Add an optional sender/conversation-scoped message retry key to the append-only Message storage. Preserve server-generated UUIDv7 message identities and allow older clients to omit the key.
2. Stage rows inside the existing producer transactions. Material Request submissions use the checked prior revision, decisions use the immutable decision ID, receipts use the delivery line ID and other events use the committed resource or message ID. Scope inbox queries to the current session recipient. Resource open calls the existing authorized read before returning a typed destination.
3. Add a newest-first cursor inbox, unread count, mark-read and destination routes under `/api/v1/notifications`. Apply the existing no-store, Web cookie/CSRF and Android-first Mobile bearer contracts. React and Flutter reuse private routing, screen controls and resource pages.
4. Verify fresh and populated PostgreSQL 18 migration, reapplication and model parity. A downgrade requires empty notification and retry-key history. Test transition failure, rollback, concurrent retry, owner-only actions, revoked destinations and both clients. Verify trusted HTTPS separately from widget checks and capture independent human and CI review gates in the stacked Draft PR.

The #42 worktree owns its DbContext model, migration, API and app navigation changes. [Implementation contract and evidence](../../implementation/NOTIFICATIONS_MVP.md).
