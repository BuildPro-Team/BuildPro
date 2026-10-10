# BuildPro — ERD Overview (Step 3.4)

This is a **simplified visual overview** for GitHub's built-in Mermaid preview. The full 31-entity logical ERD with candidate keys and foreign keys is in [`ERD.puml`](ERD.puml).

The approved procurement decision is **one RFQ belongs to exactly one Project**, and may consolidate **multiple approved Material Requests from that same Project**. It can be sent to **one or multiple Suppliers** and can generate **multiple Purchase Orders**.

```mermaid
erDiagram
    PROJECT ||--o{ MATERIAL_REQUEST : has
    PROJECT ||--o{ RFQ : owns
    MATERIAL_REQUEST ||--|{ MATERIAL_REQUEST_ITEM : contains
    MATERIAL_REQUEST ||--o{ RFQ_MATERIAL_REQUEST : linked_to
    RFQ ||--o{ RFQ_MATERIAL_REQUEST : consolidates
    RFQ ||--|{ RFQ_ITEM : contains
    MATERIAL_REQUEST_ITEM ||--o{ RFQ_ITEM_SOURCE : allocated_from
    RFQ_ITEM ||--|{ RFQ_ITEM_SOURCE : traces_to
    RFQ ||--o{ RFQ_SUPPLIER : invites
    SUPPLIER ||--o{ RFQ_SUPPLIER : invited_as
    RFQ ||--o{ QUOTATION : receives
    SUPPLIER ||--o{ QUOTATION : submits
    QUOTATION ||--o{ QUOTATION_ITEM : includes
    RFQ_ITEM ||--o{ QUOTATION_ITEM : quoted_for
    RFQ ||--o{ PURCHASE_ORDER : generates
    QUOTATION ||--o{ PURCHASE_ORDER : selected_for
    SUPPLIER ||--o{ PURCHASE_ORDER : receives
    PURCHASE_ORDER ||--|{ PURCHASE_ORDER_ITEM : contains
    QUOTATION_ITEM ||--o{ PURCHASE_ORDER_ITEM : awarded_from
    PURCHASE_ORDER ||--o{ DELIVERY : delivered_in
    DELIVERY ||--|{ DELIVERY_ITEM : carries
    PURCHASE_ORDER_ITEM ||--o{ DELIVERY_ITEM : fulfilled_by
    DELIVERY_ITEM ||--o{ DELIVERY_DISCREPANCY : may_have
```

## Approved rules

1. `RFQ.project_id` is mandatory; each RFQ belongs to exactly one Project.
2. Linked Material Requests must be approved and belong to `RFQ.project_id`.
3. `RFQItemSource` tracks the source Material Request Item and allocated quantity for each RFQ Item.
4. Total allocated quantity from a request item across RFQs cannot exceed its approved outstanding quantity.
5. `RFQMaterialRequest` and `RFQItemSource` must be consistent if both are stored.
6. Each RFQ may invite one or several Suppliers; Suppliers may submit partial quotations.
7. One RFQ may produce multiple Purchase Orders, each for one Supplier.
8. Multiple deliveries and partial receiving preserve the full RFQ-to-PO-to-delivery traceability.

## Integrity decisions to finalize in Steps 3.5–3.6

- The diagram uses **logical data types**, not a committed database engine or migration script.
- Header-level `RFQMaterialRequest` duplicates information derivable from `RFQItemSource`; keeping both requires transactional synchronization. Confirm whether to keep both or derive the header relationship.
- Cross-entity validation is required for project isolation and supplier invitation/quotation matching; simple FKs do not cover every business rule.
- `Conversation.context_type` + `context_id` represents a business-object reference without a native FK. Implementation must validate the referenced object's Project and user authorization, or replace this with explicit nullable context FKs.
- Enforce one active Quotation per `(rfq_id, supplier_id)` and unique line per `(quotation_id, rfq_item_id)`.
- Ensure `PurchaseOrder.quotation_id`, `rfq_id`, and `supplier_id` agree, and PO items correspond to awarded quotation items.
- `DeliveryItem.shipped_quantity`, `received_quantity`, and `accepted_quantity` remain distinct for damaged/short/partial deliveries.

**Note:** Both files are **design drafts**. Validate them against all Use Cases and adjust the Domain Model before treating this as a finalized schema.
