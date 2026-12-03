# Messaging MVP

[Issue #41](https://github.com/BuildPro-Team/BuildPro/issues/41) adds fixed-participant conversations and persistent messages to ASP.NET Core, PostgreSQL, React and Flutter. [Approved scope and decisions](../ai/plans/41-messaging.md)

## REST contract

All routes use `/api/v1`, authenticated HTTPS and `Cache-Control: no-store`. Web writes use the session cookie and CSRF token. Flutter uses the existing bearer transport. Create and send append records.

| Operation | Contract |
| --- | --- |
| `GET /conversations` | Current participant's scoped conversation list, with context and participant names. |
| `GET /conversation-contexts/{contextType}/{resourceId}/recipients` | Eligible recipients for the current buyer and selected context, with user name and organization. |
| `POST /conversations` | Takes `contextType`, `resourceId` and one to seven unique `participantIds` excluding the creator. Returns `201` and the conversation URI. |
| `GET /conversations/{conversationId}` | Thread and latest messages, newest first. Pass `beforeMessageId` from the response for an older page. |
| `POST /conversations/{conversationId}/messages` | Takes `content` and returns the stored message with `200`. |

The context type is `PROJECT`, `RFQ`, `PO` or `DELIVERY`. List and recipient pages use `page` and `pageSize`, defaulting to 1 and 25. History uses `pageSize` with default 25. All page sizes are capped at 100. Buyers derive the owning Project by selecting the resource. A cursor is a message UUID from the same thread. Payloads use literal plain text up to 2,000 characters. Sender identity and UTC timestamps come from the server.

Invalid sessions yield `401`, ineligible roles yield `403`, and unauthorized or missing resources use the same opaque `404`. An invalid structure or page yields `400`. Invalid contents or participant selections yield `422`. The clients refresh explicitly, preserve ordinary input failures for correction, and clear thread data on a denied read or send.

## Defense Knowledge Pack

### 1. How does a conversation start?

An eligible buyer opens a Project, RFQ, order or delivery and selects named recipients from its scoped list. The creator is included automatically. A conversation has two to eight fixed members and can include users from a single Supplier organization.

### 2. How is authorization enforced?

Every read and send requires a current active actor, an explicit participant row, and permission on the referenced resource. Managers have owning-organization scope. Procurement Officers need Project assignment. Assigned Site Engineers use Project and Delivery threads. A supplier needs the current active RFQ invitation and catalog profile, or ownership of the linked issued order or delivery.

### 3. What happens when access is revoked?

The affected user loses the entire thread, including prior messages. The thread remains in PostgreSQL for eligible participants. Sending rechecks access after the existing Project and RFQ locks so a queued reply cannot pass a completed cancellation.

### 4. How are messages stored and displayed?

Messages are append-only. The stored author and UTC time come from the authenticated request. A database foreign key to the participant pair enforces sender membership. HTML-like text renders literally in both clients. Cursor pages use message time and ID together to keep older results stable as replies arrive.

### 5. How does the migration protect existing data?

The additive migration creates Conversation, ConversationParticipant and Message using the existing Project and User relationships. Existing procurement data is preserved. Rollback refuses to remove retained conversation history.

## Verification

| Check | Result |
| --- | --- |
| .NET Release build and unit tests | Passed with zero build warnings or errors. All 257 unit tests passed. |
| PostgreSQL 18 and API | All 35 focused tests passed with zero skips. Coverage includes participant and tenant isolation, forged context and sender fields, concurrent RFQ cancellation, logged-out sessions, history pagination and OpenAPI. |
| EF migration | Fresh application, a populated Delivery upgrade, harmless reapplication, retained-history rollback refusal and model/snapshot parity passed on owned disposable databases. |
| React | Lint, 13 Node test files, production build and seven focused Playwright tests passed. Lint reported two existing React warnings. |
| Real HTTPS Web | Firefox passed creation, bidirectional send and read, literal text display, opaque denial of a different invited supplier and supplier history revocation after RFQ cancellation. The test used the production React build, ASP.NET Core and PostgreSQL 18. |
| Flutter | Analysis passed without findings. All 26 focused messaging and shared-workspace widget tests passed. |
| Native Android HTTPS | Pending. The device check found no connected Android target. |

Independent human review and exact-head GitHub Actions are separate acceptance gates.
