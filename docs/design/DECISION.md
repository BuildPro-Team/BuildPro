# BuildPro — Final Design Decision Review (Step 3.7)

**Status:** Six business decisions approved; cross-document revisions prepared locally; final schema/PR validation still required.

**Baseline:** 30 entities, `RFQItemSource` as the single stored source-allocation relation, one Project per RFQ.

## 1. Adopted decisions

| ID | Adopted decision | Practical effect |
|---|---|---|
| D-01 | Approved Material Requests are immutable | Requests in `APPROVED` state cannot have their items/quantities/specifications edited; changed requirements need a new request and Manager approval. |
| D-02 | Controlled RFQ Cancellation (Option A) | Cancel an RFQ only if **no Purchase Order is attached**. Preserve `RFQItemSource` records for history but exclude canceled RFQs from *effective* allocations, allowing re-sourcing. |
| D-03 | One Currency per RFQ (Option B), no conversion | Required `RFQ.currency_code` (ISO 4217) sets currency of all linked Quotations and POs. Currency cannot change after RFQ issue; no FX conversion or cross-currency automatic comparison. |
| D-04 | Core State Machines (Option A) | All lifecycle state changes are controlled server-side by actor/transition checks. Draft implementation transition catalog is in `STATE_TRANSITIONS.md`; exact status codes still require technical sign-off. |
| D-05 | Single Confirmed Receiving per DeliveryItem (Option A) | One final site acceptance confirmation for each DeliveryItem; confirmed quantities and receiver/time cannot be overwritten by normal user actions. A PO can still have multiple Deliveries. |
| D-06 | Strict Resource-Based Supplier Access (Option A) | Supplier users see only specifically invited RFQs, their own Quotations, their POs/Deliveries, owned supplier catalog, and authorized contextual conversations. Invitation does **not** provide full Project access. |

## 2. Model impact and preservation of previously approved rules

- **30 entities retained.** `RFQMaterialRequest` remains removed; material-request provenance is derived only via `RFQItemSource`.
- **164 logical fields:** the v0.2 model had 163; `RFQ.currency_code` is now explicitly modeled as the one additional required field.
- `MaterialRequest`, `MaterialRequestItem`, `RFQ`, `RFQItem`, `RFQItemSource`, `Quotation`, `PurchaseOrder`, `Delivery`, and `DeliveryItem` remain distinct.
- RFQ consolidation still supports many approved Material Requests **from its one Project** and one or multiple invited Suppliers.
- Procurement may award multiple Purchase Orders from one RFQ (one Supplier per PO), with no second Manager approval after the originating request approval.
- Site Engineer receiving remains distinct from Supplier delivery-status updates.

## 3. Transactional invariants to implement

### RFQ issue

Validate Project ownership, approved source requests, compatible material/units, `SUM(RFQItemSource.allocated_quantity)` equal to each issued RFQItem quantity, active allocation totals not exceeding approved source quantity, ≥1 supplier invitation, required ISO 4217 currency, and permissible status transition in one transaction.

### RFQ cancellation and release

Reject cancellation if any PO exists for the RFQ. On allowed cancellation, mark RFQ as canceled; **never delete** `RFQItemSource` rows. Active allocations count all RFQs that have not been canceled; canceled allocations no longer reserve quantities. Reallocation runs with concurrency-safe checks and transaction boundaries.

### Price and currency

`QuotationItem.unit_price` and `PurchaseOrderItem.unit_price` must be interpreted in their respective parent's RFQ currency. Compare prices only among quotations attached to the **same RFQ** or otherwise explicitly same currency. Select `DECIMAL(p,s)` and monetary rounding rules before SQL migrations.

### Receiving

A DeliveryItem may have one confirmed receipt, which atomically saves `received_quantity`, `accepted_quantity`, `received_by_user_id`, and `received_at` with any discrepancies. Subsequent normal edit/confirm attempts must fail. Separate partial Deliveries are permitted for the same PurchaseOrderItem.

### Supplier access

Every supplier-facing API call validates that the authenticated supplier organization matches the invited Supplier (`RFQSupplier`) or the Supplier linked to the Quotation/PO/Delivery. Messaging authorization checks both business context and explicit membership; never expose competitor quotations or buyer-only Project resources.

## 4. Technical details NOT fully locked by the decision votes

- Exact enum code strings and the full transition matrix in `STATE_TRANSITIONS.md` are an **implementation proposal** for technical sign-off. D-04 approves the *use of* state machines, not every specific identifier.
- Monetary `DECIMAL(p,s)` precision and rounding mode need database/backend design confirmation.
- Supplier catalog uniqueness for variants/SKUs and quotation amendment/withdrawal behavior require technical review.
- Single-confirmation receiving is approved; an exceptional correction escalation and audit retention procedure is not specified for the MVP.
- `Conversation.context_type/context_id` remains a backend-validated logical context reference, not a native FK.

## 5. Documents in this local revision bundle

- `DOMAIN_MODEL.md` — approved policy text and 30 entities.
- `ENTITY_RELATIONSHIPS.md` — quantity release and project/currency constraints.
- `ERD.puml` — required `RFQ.currency_code` field; 30 entities.
- `ERD_OVERVIEW.md` — same policy summary, draft-compatible cardinalities.
- `DATA_DICTIONARY.md` — new field and 164-field count.
- `DATABASE_RULES_AND_CONSTRAINTS.md` — replaces old pending decision notes with accepted policies.
- `STATE_TRANSITIONS.md` — proposed executable status/transition design for review.

## 6. Pre-PR sign-off gates

- [ ] Confirm exact status code vocabulary and permitted transitions.
- [ ] Confirm money decimal scale/rounding and the list/validation of supported currency codes.
- [ ] Resolve supplier catalog uniqueness and quotation amendment behavior, or document explicit MVP defaults.
- [ ] Render `ERD.puml` with PlantUML and inspect the layout; preview Mermaid in GitHub.
- [ ] Static-check ERD ↔ Data Dictionary (entities, 164 fields, keys, types, nullability).
- [ ] Confirm source allocations, cancellations, receiving once, and supplier forbidden-access cases against negative test scenarios (these are test designs, not executed backend tests).
- [ ] Check PR diff from `docs/domain-modeling` to `main` and get teammate review.
- [ ] **After sign-off** perform one coherent commit and one Pull Request; do not merge yet merely because documents exist.

**Repository caveat:** This review used locally available Step 3 files, not a fresh read of the GitHub branch. No remote files were changed by producing this bundle.
