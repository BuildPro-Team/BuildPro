# Project Management — approved domain and persistence contract

Status: **APPROVED BY PROJECT REQUESTER, 2026-10-27**, [Issue #22 approval](https://github.com/BuildPro-Team/BuildPro/issues/22#issuecomment-6449753366). Approval of policy is separate from implementation, tests, human review and CI. D01–D06 and SEC-08 remain unchanged.

## Seven approved decisions

| Decision | Approved policy |
| --- | --- |
| 01 Lifecycle | Initial ACTIVE; authorized Manager completes ACTIVE→COMPLETED when all Tasks and issued Purchase Orders satisfy the completion rules below. No reopen/cancel. Completed name/business details are immutable; authorized membership administration remains available. No automatic downstream workflow changes. |
| 02 Scope | Eligible Managers manage every Project of their active construction organization regardless of membership. E/P require current membership for reads. Rosters/selectors Manager-only. Supplier invitation and Administrator role grant no buyer Project access. Multiple roles never bypass tenant/resource scope. |
| 03 Creator | Create Project and enroll creating Manager in one transaction; server-derived organization, UUIDv7 and UTC time. No ProjectOwner field or ProjectRole entity. |
| 04 Membership | Existing active same-org buyer-role users only; explicit removal deletes the association, with stale-grant protection. User inactivation retains associations but denies access; reactivation may restore access unless removed. Manager self-removal does not remove organization-wide Manager authority. Preserve history. |
| 05 Name | Exact boundary trim below; 1–200 Unicode scalars; reject malformed Unicode, NUL and remaining C0/C1. Preserve case/composition; duplicate display names allowed. |
| 06 HTTP | [Nine-operation contract](../architecture/PROJECT_MANAGEMENT_API_CONTRACT.md) is approved for subsequent implementation. Member ETags must be available in authorized roster/add responses. No endpoint is exposed by this foundation. |
| 07 Concurrency | Resource-bound strong Project/member ETags, shadow PostgreSQL xmin, conditional rename/removal, explicit expected Project revision for completion; ordered transactional eligibility checks; no automatic business-write replay. No business revision/idempotency table. |

Buyer roles are MANAGER, SITE_ENGINEER and PROCUREMENT_OFFICER. Relevant capabilities combine within current construction organization/resource scope; Supplier-only and Administrator-only are not buyer grants. Role-assignment governance is separate.

## Unchanged logical model and physical mapping

| Table / column | Contract |
| --- | --- |
| projects.project_id | UUID PK; application UUIDv7; not empty |
| projects.organization_id | Required FK to organizations; ON DELETE RESTRICT; immutable through EF after insertion |
| projects.name | Required varchar(200); canonical checks below; no uniqueness constraint |
| projects.status | Required varchar(32), CHECK ACTIVE/COMPLETED; controlled Domain transition |
| projects.created_at | Required timestamptz; immutable server UTC creation instant |
| project_members.project_id | Required FK to projects, ON DELETE RESTRICT; first composite PK member |
| project_members.user_id | Required FK to users, ON DELETE RESTRICT; second composite PK member |
| project_members.joined_at | Required timestamptz; immutable server UTC join instant |

Only five plus three business columns. xmin is a PostgreSQL system column mapped as a shadow uint row version, never a new physical column. No created-by, owner, description, dates, budget, per-Project role or soft-delete field.

Indexes: projects(organization_id,name,project_id), project_members(user_id,project_id), plus required PK indexes. The membership PK supports roster/duplicate detection. No name unique index or speculative substring-search extension.

Canonical name: trim U+0009–000D, U+0020, U+0085, U+00A0, U+1680, U+2000–200A, U+2028–2029, U+202F, U+205F, U+3000 at boundaries only. Then require 1–200 valid Unicode scalar values; reject U+0000 and remaining U+0001–001F / U+007F–009F. Preserve interior whitespace, case and NFC/NFD composition. U+FEFF is not in this trim set. PostgreSQL checks canonical boundary/char_length/control rules; PostgreSQL text rejects NUL and its UTF8 encoding rejects malformed Unicode. Domain validates before reaching storage. Do not substitute UTF-16 .Length for scalar count.

UTC is generated server-side, truncated to PostgreSQL microsecond precision for stable revision round-trips. timestamptz stores an instant, not the caller's original timezone/DateTime.Kind. Ownership/creation/join times have no mutation methods; EF rejects changes to non-key immutable properties after save. Supported commands enforce lifecycle; raw SQL can bypass Domain transitions and is not a supported application mutation path.

## Eligibility and integrity boundary

FKs prove parent existence, not same organization, construction type, current activity, roles or management authority. Domain checks construction ownership, eligible creator/member and duplicates with a loaded member collection/current roles. The guarded PostgreSQL command store rechecks current state under locks; tests cover negative and waiting-writer cases.

Creating a Project always adds its creator via the aggregate and one SaveChanges/transaction. A member insert failure rolls back both inserts. Adding an existing pair fails without replacing joined_at; explicit removal deletes only the pair. Dormant memberships are not silently deleted. Auth session/current-user checks remain mandatory in future HTTP/resource policies; foundation persistence checks are not an implemented read-directory or endpoint policy.

No last-Manager Project-member-count restriction: Manager authority derives from organization role. Losing all active organization Managers belongs to account governance, not a fabricated Project owner/recovery workflow.

## Completion eligibility

**F67-01, owner-approved Option A (2026-11-30).** Previously, a Manager could complete a Project after its Tasks were done while issued Purchase Orders still had outstanding material demand. The Project must now meet both conditions.

1. Every Task in the Project is `COMPLETED`.
2. Every item of every `ISSUED` Purchase Order tied to the Project through its RFQ has zero remaining demand. Remaining quantity is the ordered quantity minus the sum of accepted quantities on confirmed receipts for that order item. A receipt is confirmed when its `received_at` is set. Physical arrival, dispatch, declared shipment quantities and unconfirmed receipts contribute zero. Confirmed quantities use exact decimal arithmetic.

A Project with no Tasks or no Purchase Orders satisfies the corresponding condition. Permanently unfulfilled orders may prevent completion. PO cancellation, amendments, dispute resolution, exceptional settlement and Project reopening are outside the graduation MVP.

## Locking, revisions and coordination

Supported write order: organization FOR SHARE → affected same-org Users FOR SHARE in UUID order → Project FOR UPDATE → membership changes. Recheck current actor/type/status/roles and candidate eligibility after waits. Preliminary actor/Project checks establish a safe lock plan; authoritative checks follow locks. Role/status writers retain their existing Organization→exclusive User→Session discipline. No Project→User lock inversion; no automatic retry/replay.

Project creation obtains parent/User locks before aggregate insertion. Existing mutations serialize on the Project row. Rename/completion compare the current Project revision; membership removal compares the current membership revision. Normalized no-op rename preserves xmin/revision. Member administration does not implicitly update Project xmin.

Revision digests bind resource identity, system xmin and emitted representation. Member digests also bind joined_at, projected full name and sorted buyer roles. A re-add is a new grant; its old token cannot delete the new row. Layer contracts contain unquoted opaque revisions; the HTTP boundary will quote ETag headers and roster etag strings.

Completion takes the Project row `FOR UPDATE` in its existing `READ COMMITTED` transaction. It checks the current revision and lifecycle, unfinished Tasks, then remaining issued order demand in that order. A blocked completion leaves the Project, revision and related business data unchanged.

Task writes take the same exclusive Project lock. PO issuance takes a shared Project lock before the RFQ lock and rechecks that the Project is active. Shipment and receipt writes take a shared Project lock before the exclusive PO lock. If issuance or receipt confirmation commits first, completion reads the committed order or accepted quantity. If completion locks the Project first, it rejects outstanding demand, or completes an eligible Project and prevents later issuance and new shipment creation. The check acquires no additional row locks.

## Migration and verification

One additive Project migration follows the four merged Identity/Auth/Catalog migrations. Inspect migration/designer/snapshot together and generated PostgreSQL SQL: no physical xmin DDL, no edits to applied migrations, no startup migrations/seeding. Fixture TRUNCATE names Projects and memberships explicitly with existing tables, never broad CASCADE.

Only explicitly selected owned disposable buildpro_test_* PostgreSQL 18 targets may be used; check ownership, cluster identity and isolation separately from prefix. Verify clean apply and prior-main upgrade on separate databases, reapply, model parity, exact columns, RESTRICT FKs, checks, duplicate races, rollback, identity-revocation waits and stale revisions.

[Foundation evidence](../implementation/PROJECT_MANAGEMENT_FOUNDATION.md) and [Step 4 backend evidence](../implementation/PROJECT_MANAGEMENT_BACKEND.md) separate requirements from executed results. Project APIs and authorized read queries are implemented in Step 4; React, Flutter and real client Project integration remain subsequent work. Issue #22 stays open.
