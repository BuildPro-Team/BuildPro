# Messaging MVP

[Issue #41](https://github.com/BuildPro-Team/BuildPro/issues/41) starts at [PR #63](https://github.com/BuildPro-Team/BuildPro/pull/63) commit `d4af3d9cfb1aa956f91b1650a5d895534269b163`. D06, the ERD, the Data Dictionary and MSG-01–MSG-04 require current participant and resource authorization, one Project per conversation and durable sender/timestamp metadata.

## Approved product decisions

- Buyers start conversations with two to eight named users including the creator. Membership is fixed and includes at most one Supplier organization. Eligible buyers choose recipients in a resource-scoped list. Suppliers receive access only as explicit participants.
- Owning-organization Managers and assigned Procurement Officers can participate in Project, RFQ, PO and Delivery conversations. Assigned Site Engineers can participate in Project and Delivery contexts. A Supplier requires an active RFQ invitation and catalog profile, or ownership of the linked issued PO or Delivery. Reads and sends recheck access. Resource revocation hides the affected actor's thread, and eligible participants retain history.
- Messages are append-only plain text up to 2,000 characters with server UTC timestamps, bounded pages and manual refresh. Attachments, edits, deletion, notifications and live transport are outside the MVP.

The API uses bounded GET lists, an opaque older-message cursor scoped to the conversation, buyer recipient discovery and atomic creation. Each send appends a new Message. It does not replace an existing record, so no client write version is needed. The Project or linked resource determines the Project ID server-side.

## Implementation and verification

- Keep the approved Conversation, ConversationParticipant and Message entities. Persist them with an additive migration and the existing domain, application, EF Core and ASP.NET Core boundaries.
- Resolve selected resources through their existing Project links. Query scoped recipients and conversation lists, enforce access again when reading history or sending, and use the shared authenticated Web cookie/CSRF and Flutter bearer transports.
- Add a Messages entry for eligible users and contextual entry points on buyer Project, RFQ, PO and Delivery views. Use the existing loading, paging and sanitized error components, cancellable reads and safe literal text rendering.
- Verify cross-tenant access, forged context, a nonparticipant with resource access, Supplier revocation, stale sessions, bounded history and message validation against task-owned PostgreSQL 18 fixtures. Check fresh and populated upgrades and EF model parity. Verify sending and reading through a trusted HTTPS browser against the database.
- Record the reviewer and CI gates and open a Draft PR on the PR #63 branch. Keep the existing procurement modules and database history intact.
