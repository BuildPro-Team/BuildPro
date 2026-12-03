# Issue #36 RFQ MVP plan

The RFQ workflow turns approved demand from one Project into a supplier invitation. An issued RFQ consumes approved demand until eligible cancellation. The source rows remain as history. The requester approved the lifecycle, permission scope and versioned draft on 2026-11-27.

[Issue #36](https://github.com/BuildPro-Team/BuildPro/issues/36) · [Integrated PR #60](https://github.com/BuildPro-Team/BuildPro/pull/60) · [D01–D06](../../design/DECISIONS.md) · [Data Dictionary](../../design/DATA_DICTIONARY.md#16-rfq) · [ERD](../../design/ERD.puml) · [RFQ constraints](../../design/DATABASE_RULES_AND_CONSTRAINTS.md#7-rfq-ownership-consolidation-and-source-allocations)

## Baseline and limits

- Branch `feature/36-rfq-mvp` starts at `3aa22bd77f1462b95db212e048267ce2d08945df`, the verified head of `codex/graduation-mvp-integration`. Stack its Draft PR on that branch.
- Reuse #34 Material Requests, #35 approved immutable demand and #33 active Supplier discovery. The baseline supplies authenticated Web cookie/CSRF and Flutter bearer transports. RFQ, quotation and PO persistence are absent at this commit. Quotations, awards, POs, notifications and emulator setup are outside this delivery.
- The four RFQ entities follow the ERD. `RFQItemSource` is the sole stored demand link. A Draft reserves no quantity. A successful issue checks and claims quantities atomically. An eligible cancellation releases effective allocation and preserves source history under D02.

## Confirmed product choices

| Area | Approved behavior |
| --- | --- |
| Lifecycle | `DRAFT` → `ISSUED` and `DRAFT` / `ISSUED` → `CANCELLED`. Invitation rows move `PENDING` → `INVITED` on issue and become `REVOKED` on cancellation. The deadline gates issue and future supplier submissions. Active invitees can still read issued terms after the deadline. Cancellation conceals the RFQ from Supplier views. |
| Authority | A current Procurement Officer in the owning active Construction Company must be a current Project member for writes. Create, edit and issue require `ACTIVE` Projects. Cancellation can release demand in a completed Project. Managers have owning-organization read-only access. Supplier reads require the current Supplier role, an active Supplier organization and profile, and its own active invitation. |
| Draft and quantities | One atomic save for the title, currency, deadline, source quantities and selected Suppliers. Empty Drafts are allowed. Requested quantities are derived from source sums. Consolidate only matching material, unit, exact specification and inherited required delivery date. Reuse exact MR decimal-string validation with up to three fractional digits. Changes to existing Drafts, issue and cancel are conditional on a strong aggregate ETag. |
| Downstream D02 handoff | Cancellation changes the authoritative RFQ state and revokes invitations in the same transaction. Preserve source and invitation rows. Future quotation and PO modules must serialize on the same RFQ lock, reject use or award of cancelled RFQs, and enforce the any-PO cancellation block as part of introducing PO persistence. Test the full guard with those modules when the dependent tables exist. |

## REST and client contract

| Method and route under `/api/v1` | Contract |
| --- | --- |
| `GET /projects/{projectId}/rfqs` | Paged buyer summaries scoped by current buyer authority. Includes `canCreate` for an eligible Procurement Officer on an active Project. |
| `GET /projects/{projectId}/rfq-source-items` | Paged approved source lines with material, approved and remaining quantities, unit, specification and required delivery date. Procurement only. Remaining quantities are advisory until issue. |
| `POST /projects/{projectId}/rfqs` | Create an aggregate Draft and return `201`, `Location` and ETag. |
| `GET /rfqs/{rfqId}` | Buyer detail with ETag, derived source provenance and selected Suppliers. |
| `PUT /rfqs/{rfqId}` | Replace the Draft values atomically with `If-Match`. |
| `POST /rfqs/{rfqId}/issue` · `POST /rfqs/{rfqId}/cancel` | Named commands with `If-Match`. Return updated buyer detail and ETag. |
| `GET /supplier/rfqs` · `GET /supplier/rfqs/{rfqId}` | Own issued invitations. Project and request identifiers, internal sources, and other invited Suppliers are excluded. |

Draft input contains `title`, `currencyCode`, `submissionDeadline`, `sources` (each with `materialRequestItemId` and `allocatedQuantity`) and `supplierIds`. The server derives identity, Project ownership, material snapshots, lifecycle state, totals and timestamps. Use UTC instants and exact decimal strings across both clients. Validate currencies against a pinned snapshot of the official [ISO 4217 maintenance list from SIX](https://www.six-group.com/en/products-services/financial-information/market-reference-data/data-standards.html). Both clients reuse the existing active Supplier directory for selection.

Apply authentication and CSRF through the current middleware. Return no-store on private responses. Use existing ProblemDetails conventions for `401`, role `403`, concealed `404`, malformed `400`, invalid values `422`, state or allocation conflict `409`, missing condition `428`, stale ETag `412` and unavailable persistence `503`. Check current resource scope before returning state or revision details. Clients preserve edits on validation and conflict, reload on stale state, and require an explicit write retry.

## Implementation and verification sequence

1. Record the confirmed decisions and define the DTO and transition contract. The feature branch owns the additive migration, EF snapshot, API registration, and client navigation changes.
2. Implement Domain transitions, Application contracts, and PostgreSQL EF mappings after `20261123165723_AddMaterialRequestDecisions`. Use restrictive foreign keys, junction composite keys, positive quantity constraints and scope indexes. Register the new material FK with the existing Catalog reference detector. Refuse rollback of populated RFQ history.
3. Implement authorized buyer and Supplier queries and write transactions. Recheck current identity, role, organization and Project scope under write locks. Use PostgreSQL `READ COMMITTED` with a stable lock order, locking the RFQ and affected approved source rows in sorted order before recomputing allocations. A status change and its invitation changes commit together. Use a consistent snapshot for list and detail projections.
4. Expose typed REST/OpenAPI operations and connect React and Flutter through their existing authenticated clients. Add buyer Project RFQ list, detail and edit/issue/cancel controls, and Supplier invitation list and detail. Cover loading, empty, permission, network and conflict states in both clients.
5. Verify domain and API behavior and run PostgreSQL 18 tests on fresh, owned disposable `buildpro_test_*` databases. Exercise two same-Project approved requests, over-allocation, unapproved/foreign demand, competing issues, concurrent issue/cancel, retained rows, edit after issue, permission loss and Supplier isolation. Check fresh apply, upgrade from the integrated predecessor, rollback guard and EF parity. Run Web lint, unit, build and focused browser checks, and Flutter analysis and focused tests without emulator setup.
6. Review migration and authorization behavior, update API and permission records and add the five-question defense Knowledge Pack. Verify the task-only diff, commit and push the feature ref, record verification in Issue #36 and open the Draft PR stacked on #60. Record independent review, CI and native-device evidence separately.

## Progress

- 2026-11-27. Read Issue #36 and its empty comment history, verified PR #60 head, reviewed D01–D06, the ERD and Data Dictionary, and created the dedicated local worktree. Recorded requester approval for the lifecycle, permissions and draft/API model.
- Release build and 232 .NET unit tests passed. The focused PostgreSQL 18.6 suite passed all 15 tests, including RFQ lifecycle, authorization, supplier isolation, source locks, rollback protection and OpenAPI. A rerun observed two commands waiting on the same source-row lock and verified that only one could claim the demand. Fresh apply, a populated predecessor upgrade, reapply and EF model parity passed on task-owned disposable databases.
- Web lint, 12 Node suites, the production build and two Chromium RFQ workflows passed. Lint reported two baseline warnings. A separate Firefox run against ASP.NET Core and PostgreSQL used a trusted local CA and verified Procurement draft, issue and cancel plus invited, uninvited and revoked Supplier access over real HTTPS.
- Flutter analysis and 97 focused RFQ, Project and authentication tests passed. Native Android HTTPS and secure-storage acceptance remain pending. Earlier broad .NET integration runs had test-fixture contention. The focused suite above used a database reserved for its single invocation.
- Independent review and exact-commit CI remain pending for the Draft PR.
