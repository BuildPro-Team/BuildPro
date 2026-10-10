# BuildPro — Step 3.7 Final Design Decision Review

**Status:** Six architecture/business policy choices approved; documentation synchronization and final audit outstanding  
**Scope:** BuildPro MVP, domain and logical database design  
**Working branch:** `docs/domain-modeling`  
**Basis:** Step 3 final engineering audit (F-01–F-12), corrected 30-entity model, and approved project decisions.

## 1. Approved decisions

| ID | Decision | Approved policy | Design consequence |
|---|---|---|---|
| D-01 | Material Request approvals | Material Requests become immutable after Manager approval. New quantities require a new request and new approval. | Freeze approved request lines and business fields; do not introduce `MaterialRequestRevision` for MVP. |
| D-02 | RFQ cancellation | Controlled cancellation: a Draft/Issued RFQ can be cancelled and its effective allocations released **only if no Purchase Order has been created** for it. | Preserve `RFQItemSource` historical rows; exclude cancelled, unawarded RFQs from effective allocation totals. Prevent cancelling an RFQ with any linked PO. |
| D-03 | Currency | **One currency per RFQ**, no automatic conversion. | Add required `RFQ.currency_code` (ISO 4217 code). Quotations and POs inherit the RFQ currency; enforce equality and display currency with every monetary value. |
| D-04 | Status lifecycle | Use explicit **Core State Machines** for important business records. | Define per-entity state codes, allowed transitions, actor authorization, and time restrictions. See §3 for transition candidates that still require precise vocabulary review. |
| D-05 | Site receiving | **One confirmed receiving action per Delivery Item**. | A `DeliveryItem` may have a single final receiving snapshot (`received_quantity`, `accepted_quantity`, `received_by_user_id`, `received_at`). Confirmation is immutable for ordinary users. Multiple shipment records remain supported by multiple `Delivery`/`DeliveryItem` rows. |
| D-06 | Supplier authorization | **Strict Resource-Based Supplier Access**. | Supplier users may access explicitly invited RFQs, their supplier's quotations/POs/linked deliveries, and separately authorized conversations—never general Project records or competitors' quotations merely due to an invitation. |

**Previously approved structural decisions retained:**

- Each RFQ belongs to exactly one Project; all sourced Material Requests must belong to the same Project.
- `RFQItemSource` is the only stored RFQ-to-request provenance relation; **do not reintroduce `RFQMaterialRequest`**.
- A single RFQ may consolidate several approved Material Request Items and invite one or several Suppliers.
- One RFQ may generate multiple Purchase Orders; one PO has exactly one Supplier.
- Multiple Deliveries per PO and partial deliveries are permitted.

## 2. Schema/ERD change checklist

### D-03: Currency field (required change)

Add to the `RFQ` entity in **both** `ERD.puml` and `DATA_DICTIONARY.md`:

| Entity | Field | Logical type | Nullability | Notes |
|---|---|---|---|---|
| RFQ | `currency_code` | `string` (3-character ISO 4217 code) | No | Chosen when creating the RFQ; cannot change after issue. |

Money values in `QuotationItem.unit_price` and `PurchaseOrderItem.unit_price` **use their parent RFQ's currency**. Do not add automatic exchange-rate conversion or allow suppliers to submit a quote in a different currency for that RFQ. A PO and its selected Quotation must reference the same RFQ. A fixed-precision `DECIMAL` representation is required; exact precision and rounding method still need explicit confirmation before physical migrations.

### D-02: Effective allocations

The `RFQItemSource` rows remain available for traceability after cancellation. A cancellation changes the **effective allocation calculation**, not the historical source-link rows. Validate and apply cancellation and new allocation under appropriate concurrency control.

- `RFQ` with **no PO**: cancellation may release its effective allocations.
- `RFQ` with **one or more POs** (including a PO covering only some items): cancellation is forbidden under MVP policy. Do not automatically release any unused remainder without a separately approved allocation/award rule.
- Source quantities must never be double allocated by simultaneous RFQ issue/cancellation operations.

### D-01: Approval immutability

Allow edits while a request is Draft or Modification Requested. A request approved by a Manager must not have its requested materials, quantities, units, specification, Project or source Task overwritten. Keep `MaterialRequestDecision` history. The exact status transition from Modification Requested back to Pending Approval must be represented in state rules.

### D-05: Single confirmation

Before receiving confirmation, receipt fields may be null. On confirmation, the receiving User, timestamp, received/accepted quantities, and discrepancy information must be recorded atomically. Verify `0 <= accepted_quantity <= received_quantity` and do not change a confirmed snapshot in place. A later **new shipment** is modeled as another `Delivery` and `DeliveryItem`, not as a second confirmation for the same item. Administrative corrections are a separate unresolved operating procedure; do not invent an audit-log table without approval.

### D-06: Supplier authorization

All supplier-facing API requests must authorize both the authenticated user's Supplier Organization and the exact business resource. For each operation, check the owning supplier and the relevant RFQ invitation or issued PO/Delivery association. Project ownership alone does not authorize supplier access; invitation does not grant full Project membership.

## 3. Core State Machines: candidates to lock before physical schema

The team approved **using core state machines**, but the current available decision record does not establish every exact enum value and edge. The following is a **proposed baseline**, not a claim that those exact codes have already been approved.

| Resource | Suggested MVP states | Critical transitions/guards |
|---|---|---|
| MaterialRequest | `DRAFT`, `PENDING_APPROVAL`, `MODIFICATION_REQUESTED`, `APPROVED`, `REJECTED` | Site Engineer submits; Manager decides; `APPROVED` and `REJECTED` cannot be edited. Modification Requested can be revised and resubmitted. |
| RFQ | `DRAFT`, `ISSUED`, `CANCELLED`, `CLOSED` | Procurement Officer issues; cancellation permitted only when no PO exists; source allocations and invitations validated on issue. |
| Quotation | `DRAFT`, `SUBMITTED`, `WITHDRAWN` | Supplier must be invited; submit by deadline; withdrawal and amendments require a separate deadline/award guard. Partial item awards are recorded through POs, not inferred from a single quote-wide `SELECTED` state. |
| PurchaseOrder | `DRAFT`, `ISSUED`, `PARTIALLY_DELIVERED`, `COMPLETED` | Procurement issues selected offer; delivery updates affect fulfillment; PO cancellation/amendment after issue is not authorized merely by the RFQ cancellation policy. |
| Delivery | `PREPARING`, `DISPATCHED`, `ARRIVED`, `RECEIVED` | Supplier updates authorized shipping statuses; only an authorized receiver can confirm a DeliveryItem, one time. |

Avoid silently creating `CANCELLED` PO and receipt-correction pathways until their business rules are decided. Enumerations must match between application, schema, API validation, and test fixtures. Receiving of partial quantities is represented at DeliveryItem/PO balances, not necessarily by a separate `PARTIAL` DeliveryItem confirmation.

## 4. Mandatory authorization tests

1. Supplier not invited to RFQ tries to read it → **deny**.
2. Invited Supplier tries to access a different Supplier's Quotation → **deny**.
3. Supplier with invited RFQ tries to list all buyer Projects or Material Requests → **deny**.
4. Supplier who owns a PO views that PO and its related Delivery → **allow**, subject to account status.
5. Supplier tries to confirm on-site receiving → **deny**.
6. Supplier tries to join a Project-wide Conversation with no explicit conversation permission → **deny**.
7. Procurement attempts to attach a Project B Material Request Item to a Project A RFQ → **deny**.
8. RFQ cancelled with no PO then same source quantity is reused in a new RFQ → **allow**, subject to transactional validation.
9. RFQ with any PO is cancelled → **deny**.
10. Manager-approved Material Request Item quantity is edited → **deny**.
11. Supplier offers a currency other than the RFQ currency → **deny**.
12. Second receiving confirmation for the same DeliveryItem → **deny**.

## 5. Document synchronization required before PR

| File | Required synchronization |
|---|---|
| `docs/design/DOMAIN_MODEL.md` | Insert D-01–D-06 into business invariants, especially RFQ currency, approval immutability and one-time receiving. |
| `docs/design/ENTITY_RELATIONSHIPS.md` | Record derived request links, one-project scope, and effective allocation release after cancellation. |
| `docs/design/ERD.puml` | Add `RFQ.currency_code`; preserve 30 entities; verify existing receiving columns and key relationships. |
| `docs/design/ERD_OVERVIEW.md` | Note currency is RFQ-scoped and no conversion occurs; preserve draft vs issued cardinality distinction. |
| `docs/design/DATA_DICTIONARY.md` | Add the RFQ currency row and document receipt confirmation immutability and ownership. |
| `docs/design/DATABASE_RULES_AND_CONSTRAINTS.md` | Replace pending decision language on the six policies, specify DB-vs-backend enforcement and negative tests. |
| `docs/DECISIONS.md` | Append these approved policies or link to this decision review; avoid contradictory earlier statements. |
| `docs/analysis/USE_CASES.md` | Check multi-request RFQ sourcing, cross-project denial, supplier access and one-time receiving; update if needed. |

## 6. Final review outcome

**Decision review:** Approved policies recorded.  
**Logical model:** 30 existing entities remain the target; `RFQ.currency_code` is a pending **field addition**, not an entity.  
**Cross-file consistency:** **Not yet verified after the six new decisions**.  
**GitHub pull request:** **DO NOT MERGE YET**.

### Remaining work

- [ ] Apply all six decisions to the design files and previously approved `DECISIONS.md`.
- [ ] Confirm final ISO currency code handling, DECIMAL precision and money rounding rules before SQL migration.
- [ ] Confirm precise state codes/transitions and edge cases (including quote withdrawal and cancellation of partially awarded RFQs).
- [ ] Resolve any operational receiving correction procedure without silently rewriting confirmed records.
- [ ] Re-check ERD ↔ Data Dictionary entity/field parity; static inspection and renderer validation.
- [ ] Inspect all Step 3 files in the actual branch, run final audit, then create **one reviewable PR** to `main`.

**Suggested next action:** Update `ERD.puml` and `DATA_DICTIONARY.md` together for the approved per-RFQ currency rule, and then update the policies file. Avoid an additional commit until coordinated edits are reviewed locally.
