# Quotation comparison and Purchase Orders MVP

Issues [#38](https://github.com/BuildPro-Team/BuildPro/issues/38) and [#39](https://github.com/BuildPro-Team/BuildPro/issues/39) use the exact [PR #59](https://github.com/BuildPro-Team/BuildPro/pull/59) baseline `58f306bd9c0e92f2f77d14d4825ddddb03b48048`. The requester approved the following decisions on 2026-11-28. The existing [ERD](../../design/ERD.puml), [Data Dictionary](../../design/DATA_DICTIONARY.md#22-purchaseorder), [D02–D06](../../design/DECISIONS.md) and [PO-01–PO-10](../../design/DATABASE_RULES_AND_CONSTRAINTS.md#9-awards-and-purchase-orders) define the logical model.

## Approved decisions

- Buyers compare submitted offers as they arrive, including a single offer. Selection requires an issued RFQ, an active Project and a current Procurement Officer Project member. The response deadline controls quotation submission. Selection is available before and after it. Managers in the owning active organization have read-only access.
- Only submitted offers from active invited Suppliers in active Supplier organizations are eligible. Confirmation selects one quotation and immediately persists an immutable `ISSUED` PurchaseOrder and its items. One quotation can produce one PO. Orders from different Supplier quotations can share the same RFQ. Draft orders, amendments, cancellation, notes, Delivery and Receiving are deferred.
- The server generates globally unique PO numbers. Orders inherit RFQ currency and snapshot quoted unit prices at up to four fractional digits. Quantities use up to three fractional digits. Displayed line and order totals are exact products and sums, with up to seven fractional digits and no currency rounding. Current active Supplier users in the owning active Supplier organization can read their issued orders, including when the catalog profile becomes inactive.

## Contract and persistence

| Operation under `/api/v1` | Contract |
| --- | --- |
| `GET /rfqs/{rfqId}/quotation-comparison` | Scoped comparison with RFQ currency and state, remaining demand by RFQ item, Supplier terms and eligible offers. Includes a strong ETag and a server selection capability. Cancelled RFQs yield an empty comparison for authorized buyers. |
| `POST /rfqs/{rfqId}/purchase-orders` | Accepts `quotationId` and one or more unique `items` with `quotationItemId` and exact decimal-string `orderedQuantity`. Requires the comparison ETag in `If-Match`. Returns `201`, Location and the issued PO. |
| `GET /purchase-orders`, `GET /purchase-orders/{id}` | Paged and individual buyer views scoped by owning organization and Project. |
| `GET /supplier/purchase-orders`, `GET /supplier/purchase-orders/{id}` | Own issued orders only. These views expose order context and terms within Supplier scope. |

The two business tables use the ERD fields, restrictive foreign keys, unique global PO numbers, one PO per quotation and a unique quotation line per order. One transaction takes the existing RFQ row lock, rechecks buyer and supplier eligibility, compares the revision, checks offered and remaining quantities, and persists the order and snapshots. Issuance first takes the shared Project row lock and verifies the Project is active. This serializes with the exclusive [Project completion lock](../../design/PROJECT_MANAGEMENT_CONTRACT.md#locking-revisions-and-coordination). RFQ cancellation takes the same RFQ row lock and checks for any PO before changing allocations or invitations. The additive migration follows Supplier Quotations and protects retained PO history on rollback.

Use authenticated Web cookie/CSRF and Flutter bearer transports. Return no-store, bounded paging, sanitized errors, opaque 404 for unscoped resources, 403 for ineligible roles, 412 for stale comparisons and stable conflict codes for state or allocation changes. Verify backend and client paths, cross-tenant scope, quote and RFQ quantities, duplicate issuance, race with cancellation, exact snapshots, fresh/upgrade migrations and EF model parity on task-owned PostgreSQL 18. Publish one Draft PR only after these checks and record independent review and CI separately.
