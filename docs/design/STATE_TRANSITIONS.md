# BuildPro — Core State Machines (Implementation Proposal)

**Step:** 3.7, Decision D-04  
**Policy status:** Core state machines **approved**. Exact status literals and transition vocabulary below are **proposed**, pending final technical review.  
**Purpose:** Make backend mutations explicit and enforceable; UI displays cannot bypass these rules.

## 1. MaterialRequest

| From | Action | To | Authorized actor / conditions |
|---|---|---|---|
| `DRAFT` | Submit | `PENDING_APPROVAL` | Site Engineer; ≥1 valid line in a Project |
| `PENDING_APPROVAL` | Approve | `APPROVED` | Authorized Manager; record MaterialRequestDecision |
| `PENDING_APPROVAL` | Reject | `REJECTED` | Authorized Manager; record decision |
| `PENDING_APPROVAL` | Request Changes | `MODIFICATION_REQUESTED` | Authorized Manager; record decision |
| `MODIFICATION_REQUESTED` | Edit | `MODIFICATION_REQUESTED` | Original authorized requester; no sourced RFQ lines |
| `MODIFICATION_REQUESTED` | Resubmit | `PENDING_APPROVAL` | Site Engineer; validate amended lines |

**Terminal handling:** Approved and Rejected documents are not edited in place; a new demand is a new MaterialRequest with a fresh approval. No automatic approval carry-over.

## 2. RFQ

| From | Action | To | Conditions |
|---|---|---|---|
| `DRAFT` | Issue | `ISSUED` | Procurement; correct Project, source totals, ≥1 supplier, fixed currency, deadline |
| `DRAFT` | Cancel | `CANCELLED` | Procurement; no PO attached |
| `ISSUED` | Cancel | `CANCELLED` | Procurement; **no PO attached**, regardless of quotations |
| `ISSUED` | Close | `CLOSED` | Procurement; award/close conditions to be specified |

`CANCELLED` is terminal. Cancellation preserves source rows and excludes them from effective allocated totals. `ISSUED` cannot change Project/currency/source-line terms in place. If any PO exists, reject cancel; any required PO reversal is a separate later workflow.

## 3. Quotation

| From | Action | To | Conditions |
|---|---|---|---|
| `DRAFT` | Submit | `SUBMITTED` | Invited Supplier; RFQ issued, accepting quotes and within deadline; ≥1 valid offered line |
| `DRAFT` | Withdraw draft | `WITHDRAWN` | Own Supplier |
| `SUBMITTED` | Withdraw | `WITHDRAWN` | Own Supplier; only if withdrawal policy allows it and no awarded PO exists |

**Unresolved technical detail:** Whether a submitted Quotation can be replaced before deadline versus an entirely new version. No silent in-place price change after PO award.

## 4. PurchaseOrder

| From | Action | To | Conditions |
|---|---|---|---|
| `DRAFT` | Issue | `ISSUED` | Procurement; selected quotation, one supplier, valid source lines and currency |
| `ISSUED` | Complete | `COMPLETED` | Procurement after fulfillment; actual acceptance and discrepancies reconciled |

**MVP restriction:** Direct RFQ cancellation is not permitted if *any* PO exists. PO cancellation/amendment is **not designed here**, rather than implicitly enabled.

## 5. Delivery / DeliveryItem Receiving

| From | Action | To | Conditions |
|---|---|---|---|
| `PREPARING` | Dispatch | `DISPATCHED` | Own Supplier; valid PO/shipment lines |
| `DISPATCHED` | Mark Arrived | `DELIVERED` | Own Supplier; physically at site (not acceptance) |

For a DeliveryItem, a receipt confirmation is **not another repeated Delivery status**; it is indicated by an atomic write to `received_quantity`, `accepted_quantity`, `received_by_user_id` and `received_at`. One confirmed receipt per item; an attempted second confirmation is rejected. Separate Deliveries support multiple shipments against the same PO.

## 6. Supplier-resource authorization overlay

- Supplier profile/catalog: own supplier organization only.
- RFQ: only if linked by `RFQSupplier` and request has been issued for that supplier.
- Quotation: only own supplier's quotation for an invited RFQ; never competitors.
- PurchaseOrder: only when `PurchaseOrder.supplier_id` equals authenticated Supplier profile.
- Delivery: only for a PO owned by authenticated Supplier. Delivery status actions do not grant site receiving permission.
- Conversation: only when the Supplier user is an explicitly authorized participant and the business context belongs to that supplier. Invitation alone does not authorize unrelated Project-wide conversations.

## 7. Mandatory negative tests

1. Update `APPROVED` MaterialRequestItem → **reject**.
2. Issue RFQ with sources from another Project → **reject**.
3. Change currency after issuing RFQ → **reject**.
4. Submit quote using a different currency from RFQ → **reject**.
5. Cancel an RFQ with any PO attached → **reject**.
6. Cancel unawarded RFQ → **success**, retained source provenance, effective allocated total reduced.
7. Submit Quotation as uninvited Supplier → **reject**.
8. View another Supplier's Quotation → **reject / do not disclose**.
9. Confirm same DeliveryItem twice → **reject**.
10. Supplier attempts to confirm site receipt → **reject**.
11. Supplier opens unrelated Project dashboard/conversation → **reject**.

**Important:** These are proposed **test scenarios**, not executed results. Do not label the exact enum strings above as approved until the team checks them against the UI/API design.
