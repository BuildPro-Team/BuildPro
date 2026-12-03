# Notifications MVP

The in-app inbox persists system-generated events, lets signed-in users read their own notifications and checks the current resource permission when they open a destination. The [approved event and recipient matrix](../ai/plans/42-notifications.md) applies to the Backend, PostgreSQL, React and Flutter. Delivery is in-app only.

## API

All requests use the current session and return `Cache-Control: no-store`. Web uses the same-origin session cookie and requires CSRF for marking read. Android-first Mobile uses the Auth-owned bearer transport. Authenticated users can list their own inbox, including when their former business access has been revoked.

| Operation | Result |
| --- | --- |
| `GET /api/v1/notifications?isRead=false&cursor=<id>&limit=25` | `{ data, nextCursor }`. Filters and cursor are optional. `limit` defaults to 25 and accepts 1–100. Each row has `notificationId`, `notificationType`, `content`, `isRead` and UTC `createdAt`. Rows are newest first by timestamp and ID. |
| `GET /api/v1/notifications/unread-count` | `{ count }` for the current recipient's unread rows. |
| `POST /api/v1/notifications/{notificationId}/mark-read` | `204` with an empty response. The command is idempotent by effect. |
| `GET /api/v1/notifications/{notificationId}/destination` | `{ resourceType, resourceId, supplier }` after current resource permission succeeds. Clients map typed targets to existing protected screens. |

A missing or unowned notification and a revoked destination return the same opaque `404`. Invalid queries return `400`. Expired or absent sessions return `401`. The list and count expose only inbox metadata, generic event text and the recipient’s unread total. Marking read is separate from opening a destination.

## Persistence and retries

The `notifications` table keeps exactly the six [approved model fields](../design/DATA_DICTIONARY.md#30-notification), including `is_read BOOLEAN NOT NULL DEFAULT FALSE`. The companion `notification_links` table holds typed logical destinations and a unique recipient/event key. Its composite foreign key binds each link to the same inbox recipient. The resource type determines authorization and navigation. The resource itself is rechecked using the existing read contract on open and again when the destination page loads.

Business operations and their notification records commit together. Existing version, state and immutable-receipt rules govern business retries. Messaging accepts an optional UUID `clientMessageId` on its existing send request. A repeat with the same conversation, sender, key and normalized content returns the original message. A repeat with different content returns `409 MESSAGE_ID_CONFLICT`. Clients keep the key when they retry the same draft. Changing the draft or completing a send clears it. Without a key, each valid request appends its own message. The nullable retry column and partial unique index preserve prior messages and server-generated UUIDv7 IDs. The disposable Docker runtime grants read and insert on both inbox tables, plus column-level update on the read flag.

## Knowledge Pack

1. **Who gets notified?** Active, eligible recipients in the [event matrix](../ai/plans/42-notifications.md), with the actor excluded.
2. **What keeps the workflow and inbox consistent?** The existing producer transaction commits or rolls back the state change, notifications and links together.
3. **How do message retries avoid duplicates?** The stored request key is scoped to sender and conversation. The recipient/event uniqueness rule separately prevents duplicate inbox records.
4. **Can a notification grant resource access?** Every open runs the current resource read policy. Revoked resources return an opaque `404` while generic inbox history remains.
5. **How is the schema upgraded?** An additive migration follows Messaging, retains history and existing indexes, and refuses a destructive downgrade while notification records or retry keys remain.

## Verification

- Pinned .NET Release build passed with zero warnings or errors. All 258 unit tests and 96 focused API/PostgreSQL and workflow regression tests passed with zero skips.
- Fresh PostgreSQL 18 migration, exact six-column schema, unread default, EF parity, populated PR #64 upgrade, reapplication and retained-history rollback refusal passed. The upgrade test also passed on a separate owned disposable database.
- PostgreSQL and API checks covered eligible recipient sets, duplicate suppression, atomic rollback on a notification constraint failure, cookie/CSRF and bearer authorization, foreign inbox and cursor denial, idempotent mark-read and resource revocation.
- React lint, 14 Node test files, production build and four focused Chromium tests passed. Lint reported two existing React warnings. Flutter analysis and seven focused widget tests passed. The Docker runtime-grants tool built and its 16 local regression tests passed.
- Real Firefox over trusted HTTPS exercised message send, persistence, React inbox and unread count, CSRF mark-read, authorized open and subsequent RFQ revocation. The live Mobile bearer API hid and denied a different recipient's record over trusted HTTPS.
- Native Android HTTPS remains pending because no Android device or usable emulator was available. Independent human review and GitHub CI are separate gates.
