# BuildPro — Step 3 Approved Design Decisions

**Project:** BuildPro — B2B Construction Management, Procurement and Material Supply Platform  
**Phase:** Step 3.7 — Domain and Database Design Review  
**Status:** Six business policy choices approved by the project team; physical database implementation still requires validation.  
**Baseline date:** 2026-10-10

## 1. Approved decisions

| ID | Topic | Approved policy | Impact |
|---|---|---|---|
| D01 | Material Request changes | **Immutable After Approval** | No editing approved materials, quantities, units or specifications. New needs require a new MR and Manager approval. No `MaterialRequestRevision` for the MVP. |
| D02 | RFQ cancellation | **Controlled Cancellation** | Cancel a Draft or unawarded Issued RFQ (including one with quotations) and release its effective allocated demand transactionally. Once any PO exists, direct RFQ cancellation is blocked. Preserve source history and invalidate unawarded offers. |
| D03 | Currency | **One Currency per RFQ** | Introduce mandatory `RFQ.currency_code` (ISO 4217); all quotation and PO amounts for that RFQ are denominated in this currency. No automatic FX conversion. Freeze the currency on RFQ issue. |
| D04 | Status transitions | **Core State Machines** | State-changing operations are explicitly validated against permitted transitions and authorized actors in the backend. Drafts, approvals, RFQ issuance/cancellation, quotation submission, PO issuance and delivery receiving must not be controlled by arbitrary client-supplied status values. |
| D05 | Receiving | **Single Confirmed Receiving per Delivery Item** | Each DeliveryItem has at most one confirmed receiving snapshot. Once confirmed, its receipt quantities and receiver metadata are immutable; corrections need a separately authorized documented process, not silent overwriting. Multiple DeliveryItems/Deliveries remain supported. |
| D06 | Supplier authorization | **Strict Resource-Based Supplier Access** | Supplier users from supplier organizations see only explicit invitations, their supplier's own quotations/POs/deliveries and conversations they are authorized to join. An RFQ invitation does **not** grant broad Project access. Enforce backend object-level checks. |

## 2. Previously approved invariants still apply

1. **One RFQ belongs to exactly one Project.** Its source Material Requests must belong to that same Project.
2. One RFQ can consolidate several approved Material Requests and invite one or more suppliers.
3. **`RFQItemSource` is the sole stored source-provenance junction.** No `RFQMaterialRequest` entity/table.
4. Multiple POs can originate from one RFQ; each PO belongs to one Supplier and traces to that RFQ's Project.
5. Material quantities are independently tracked through request, RFQ, quote, order, shipment and receiving stages.
6. Supplier selection is carried out by Procurement Officer; no second Manager approval is required after MR approval.

## 3. Enforcement-level rules

### D01 — Material Request approval
- `DRAFT`: permitted to edit by authorized Site Engineer.
- Under Manager review: the submitted request content is frozen.
- Modification requested: authorized requester can revise and resubmit for approval.
- `APPROVED`: immutable item quantities/specifications. Changes require a **new** Material Request, not an in-place edit.
- Rejected requests do not automatically become approved or available for RFQ sourcing.

### D02 — RFQ allocation accounting
- A Draft RFQ may hold proposed source lines, but does **not** reserve demand as an effective allocation.
- Issuance atomically checks and claims available approved source quantities; sum of effective allocations cannot exceed eligible demand.
- A canceled RFQ **with no issued PO** stops counting toward effective allocations; preserve its RFQItemSource records as historical evidence.
- RFQ cancellation is **blocked if any PO exists** against that RFQ. Handling PO cancellation, amendments and resulting allocation balances is a later explicitly controlled workflow.
- Parallel issue/cancel actions must use transactions and concurrency control to prevent double sourcing.

### D03 — Single currency per RFQ
- `RFQ.currency_code` is a required ISO 4217 code selected by Procurement before issue.
- The same currency applies to all QuotationItems and PurchaseOrderItems that originate from that RFQ; prices are stored in fixed-precision decimals.
- Supplier quotation in a different currency is rejected or entered in the RFQ currency; **no exchange rates or automatic conversion** in MVP.
- An issued RFQ's currency must not change; all financial comparisons show the RFQ's currency.

### D04 — Core state machines
- Changes to `MaterialRequest.status`, `RFQ.status`, `Quotation.status`, `PurchaseOrder.status`, and `Delivery.status` must be validated against a documented transition table.
- The team approved **state-machine enforcement as a principle**, not a complete list of concrete database enum labels. Exact state codes, permissible correction paths and transition permissions must be reviewed at implementation planning.
- Typical checkpoints: submit MR, Manager decision, issue RFQ, cancel unawarded RFQ, submit quotation before deadline, issue PO from selected supplier offer, confirm delivery receipt.
- The API must reject unauthorized and invalid transitions; client-side hiding is not sufficient.

### D05 — Confirmed receiving
- Site Engineer is authorized to confirm receipt after checking a shipped DeliveryItem.
- A DeliveryItem may have one confirmed receipt only; the receipt snapshot is immutable once confirmed.
- Store received, accepted, receiver and timestamp; discrepancies are separate records.
- A further shipment is represented as another Delivery/DeliveryItem, not an overwrite of the confirmed receipt.

### D06 — Supplier resource access
- Authenticate the User and verify membership in the corresponding Supplier organization.
- Viewing an RFQ requires an active, authorized `RFQSupplier` invitation for that Supplier.
- Supplier quotation data is visible only to that Supplier and explicitly authorized buyer-side procurement roles.
- Supplier PO and Delivery access requires matching Supplier ownership through the PO relationship.
- Contextual messages require explicit conversation participation **and** permission to the referenced resource; never infer broad Project membership from a supplier invitation.
- Use safe forbidden/not-found handling to avoid exposing another Supplier's commercial data.

## 4. Traceability against engineering audit

| Audit finding | New disposition | Remaining implementation work |
|---|---|---|
| F-01/F-10 RFQ source model | Resolved: only `RFQItemSource`, 30 entities | Validate PR versions and diagrams |
| F-02 MR revision | Policy approved (D01) | Build transition validators and tests |
| F-03 RFQ cancellation | Policy approved (D02) | Model effective allocation query and concurrency tests |
| F-04 Currency | Policy approved (D03) | Add RFQ currency field; choose money scale and rounding before SQL |
| F-05 Status transitions | Approach approved (D04) | Finalize exact statuses and transition/actor table before backend coding |
| F-06 context FK notation | Corrected in dictionary | Enforce logical context permission at API |
| F-07 Notification read flag | Corrected: NOT NULL DEFAULT FALSE | Verify eventual SQL migration |
| F-08 receiving history | Policy approved (D05) | Design authorized correction procedure if ever needed |
| F-09 Supplier permissions | Policy approved (D06) | Implement object-level authorization and negative tests |
| F-11 overview cardinalities | Labeled draft-compatible vs issuance requirements | Verify diagrams |
| F-12 dictionary descriptions | Improved in previous fix | Final editorial spot-check |

## 5. Still technical details, not new business decisions

- Chosen database engine and SQL column widths, indexes, constraints and triggers.
- Monetary `DECIMAL(p,s)` precision and rounding mode; ISO currency code validation.
- Exact enum/state codes and actor-specific transition matrix (must be finalized before implementation).
- RFQ/Quotation revisions, amendment policy after issue, PO cancellation and dispute correction process: remain outside the initial supported happy-path; do not silently assume automatic reversals.
- Supplier-material SKU uniqueness and notification infrastructure follow their own decisions. The [PO MVP approval](../ai/plans/38-39-purchase-orders.md) fixes global order numbering and exact amount precision.

## 6. Required pre-merge verification

- [ ] Confirm GitHub branch includes the latest files from this baseline.
- [ ] Ensure ERD and Data Dictionary agree on 30 entities and required `RFQ.currency_code`.
- [ ] Ensure no `RFQMaterialRequest` table or actual FK reference exists.
- [ ] Review each of D01–D06 in Domain, Relationships and Constraint documentation.
- [ ] Re-render both diagrams in their native renderers.
- [ ] Verify one GitHub PR from `docs/domain-modeling` to `main` after team review.

**Important:** This is an approved conceptual design baseline, not an executable migration or proof that authorization and transaction tests have passed.
