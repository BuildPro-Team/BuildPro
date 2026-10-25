# Technical authentication session schema

**Status:** APPROVED technical extension by explicit project-requester ADR-007 approval, 2026-10-24; IMPLEMENTED in the backend and additive migration `20261024181141_AuthenticationSessions`; [verification evidence](../implementation/AUTHENTICATION_VERIFICATION.md). Owner: Issue #11 (`alaa452`). PR #14 approved documentation only; Issue #11 separately authorized implementation. Only isolated disposable databases were migrated during verification.

## Boundary and authority

The [business domain model](DOMAIN_MODEL.md), [logical relationships](ENTITY_RELATIONSHIPS.md), [ERD](ERD.puml) and [dictionary](DATA_DICTIONARY.md) remain **30 business entities / 164 logical fields**. This separate technical extension adds exactly one infrastructure table, `authentication_sessions`, linked to existing `User`. It does not rename/recount business entities, edit procurement relationships or introduce RefreshToken/AuditLog tables. A technical persistence model may live in Infrastructure while Application consumes interfaces; Domain receives no persistence/transport dependency.

Authority: [ADR-007](../architecture/ARCHITECTURE_DECISIONS.md#9-adr-007--authentication-and-session-lifecycle), [lifecycle/concurrency/API contract](../architecture/AUTHENTICATION_SESSION_CONTRACT.md). Current code maps the four Identity business entities plus this technical session model, as recorded in the [persistence baseline](../../backend/src/BuildPro.Infrastructure/Persistence/README.md).

## Physical field dictionary

| Column | PostgreSQL type | Null | Purpose / invariant |
| --- | --- | --- | --- |
| `session_id` | uuid | No | PK, application UUIDv7, nonzero; never the secret |
| `user_id` | uuid | No | FK to `users.user_id`; one User to many technical sessions |
| `token_hash` | bytea | No | Unique SHA-256 digest of 32 decoded random bytes; exactly 32 bytes |
| `transport` | varchar(32) | No | `WEB_COOKIE` or `MOBILE_BEARER`; immutable |
| `created_at` | timestamp with time zone | No | Trusted UTC creation instant; immutable |
| `last_activity_at` | timestamp with time zone | No | Initialized to creation; monotonically advances only under conditional renewal |
| `idle_timeout_seconds` | integer | No | Positive per-session snapshot; initial 1800; immutable |
| `absolute_expires_at` | timestamp with time zone | No | Creation plus configured lifetime (initial 8 hours); immutable |
| `revoked_at` | timestamp with time zone | Yes | NULL until revoked; once set, never cleared or changed |

Persisting idle duration prevents later configuration changes from extending or resurrecting existing sessions. Idle deadline is derived from activity plus this duration, capped by absolute expiry; no duplicate deadline/status/roles/organization/password column is needed. Effective activity-write interval is bounded by half this row's idle duration; see the canonical lifecycle contract.

## Constraints and indexes

- PK `pk_authentication_sessions(session_id)` and nonzero session-ID CHECK.
- FK `fk_authentication_sessions_users(user_id)` to users, ON DELETE RESTRICT. Session cleanup/deletion must be explicit; deleting an account must not silently erase security records.
- Unique index `ux_authentication_sessions_token_hash(token_hash)` for bounded credential lookup; CHECK octet_length(token_hash) = 32. On the practically improbable issuance collision generate a new random secret; never overwrite/reuse an existing row.
- Index `ix_authentication_sessions_user_id(user_id)` for user revocation. Existing `users.organization_id` index supports organization-wide revocation via users; do not duplicate organization identity in sessions.
- Index `ix_authentication_sessions_absolute_expires_at(absolute_expires_at)` for bounded expiry cleanup. Additional indexes need measured justification; do not index every activity write by default.
- CHECK transport in the two documented values; idle_timeout_seconds > 0 and <= absolute lifetime in seconds; absolute_expires_at > created_at; created_at <= last_activity_at < absolute_expires_at; revoked_at IS NULL OR revoked_at >= created_at.
- Backend rejects non-UTC values and enforces immutability/monotonic activity/one-way revocation. Cross-table active status/current roles, login eligibility and revocation atomicity require Application/Infrastructure transactions, not just CHECK constraints.

## Creation, retention and safe migration

All existing users initially have zero sessions; no credential backfill, account edits or seeding. Add table plus indexes/FK in one reviewed forward migration after the four-entity baseline. Review companion designer/snapshot and pending-model parity; confirm migration order with the other developer against concurrent schema work before merge. Do not edit an applied migration or claim approved schema is already installed.

Expiry/revocation validity never depends on a cleanup worker. Cleanup may remove expired/revoked rows in bounded batches; retention/scheduling is an operational prerequisite to settle before enabling that cleanup, not authorization for a new audit store. This table is not durable audit history. Keep raw credentials out of database backups as well as primary records; restrict store/backup access. A read-only digest leak does not directly reveal a high-entropy secret; database write/application compromise can still defeat authentication.

Test fixture ResetAsync includes authentication_sessions with user_roles/users/roles/organizations in the same test-only TRUNCATE statement; it does not use CASCADE that could hide unintended references. Verify fresh apply and upgrade from the current baseline on separate, owned disposable PostgreSQL 18 databases; database prefix alone is insufficient. Fresh apply and data-preserving baseline upgrade were executed on separately verified disposable targets; no shared/development database was accessed.

Rollback of code/configuration must stop accepting sessions if reverting the scheme. Prefer leaving the additive table in place for a compatible forward fix. A Down migration dropping sessions destroys credentials and logs out users; it requires a deliberate reviewed operational action, never automatic startup rollback. D01–D06 and all business tables remain unchanged.
