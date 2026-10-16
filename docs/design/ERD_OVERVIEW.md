# BuildPro — ERD Overview (Step 3.7, revised v0.3)

This GitHub-renderable Mermaid diagram summarizes the **procurement core** of BuildPro. The complete **30-entity logical ERD** (candidate PKs/FKs and wider supporting modules) is in [`ERD.puml`](ERD.puml).

## Approved scope and RFQ source design

- **Every RFQ belongs to exactly one Project.** `RFQ.project_id` is required.
- A single RFQ may combine **multiple approved Material Requests from the same Project**. Cross-project sourcing is forbidden.
- **`RFQItemSource` is the only persisted request-to-RFQ source junction**; it stores `allocated_quantity` per original Material Request Item. The contributing Material Requests are **derived**, not linked by a second table.
- An RFQ may invite **one or more Suppliers**. Suppliers may submit partial quotations according to business rules.
- One RFQ can produce **multiple Purchase Orders**, but every PO is issued to **one Supplier** and remains traceable to the RFQ's Project.
- One PO can have multiple partial deliveries; shipped, received and accepted quantities are distinguished.
- Every RFQ stores a required `currency_code` (ISO 4217); related supplier quotations and POs use that currency without automatic conversion.
- Approved MRs are immutable. A canceled RFQ with no PO releases effective sourcing allocations; RFQs with POs cannot be directly canceled.
- One confirmed receiving snapshot per DeliveryItem; supplier access is explicit and resource-scoped.

```mermaid
erDiagram
    PROJECT ||--o{ MATERIAL_REQUEST : has
    PROJECT ||--o{ RFQ : owns
    MATERIAL_REQUEST ||--o{ MATERIAL_REQUEST_ITEM : contains
    MATERIAL_REQUEST_ITEM ||--o{ RFQ_ITEM_SOURCE : allocated_into
    RFQ_ITEM ||--o{ RFQ_ITEM_SOURCE : sources_from
    RFQ ||--o{ RFQ_ITEM : contains
    RFQ ||--o{ RFQ_SUPPLIER : invites
    SUPPLIER ||--o{ RFQ_SUPPLIER : invited_as
    RFQ ||--o{ QUOTATION : receives
    SUPPLIER ||--o{ QUOTATION : submits
    QUOTATION ||--o{ QUOTATION_ITEM : includes
    RFQ_ITEM ||--o{ QUOTATION_ITEM : quoted_for
    RFQ ||--o{ PURCHASE_ORDER : generates
    QUOTATION ||--o{ PURCHASE_ORDER : selected_for
    SUPPLIER ||--o{ PURCHASE_ORDER : receives
    PURCHASE_ORDER ||--o{ PURCHASE_ORDER_ITEM : contains
    QUOTATION_ITEM ||--o{ PURCHASE_ORDER_ITEM : awarded_from
    PURCHASE_ORDER ||--o{ DELIVERY : delivered_in
    DELIVERY ||--o{ DELIVERY_ITEM : carries
    PURCHASE_ORDER_ITEM ||--o{ DELIVERY_ITEM : fulfilled_by
    DELIVERY_ITEM ||--o{ DELIVERY_DISCREPANCY : may_have
```

### Derived provenance path — not an extra table

```text
RFQ
  └── RFQItem
       └── RFQItemSource (allocated_quantity)
            └── MaterialRequestItem
                 └── MaterialRequest
                      └── Project
```

For example, `RFQ-010` (Project A) can consolidate 300 bags of cement from `MR-001` (Project A) and 200 bags from `MR-002` (Project A) into one 500-bag RFQ item. A request from Project B cannot contribute to it. Each source quantity is stored in its own `RFQItemSource` row.

## Cardinality and validation notes

- This overview shows **draft-compatible cardinalities**: a newly created Draft may have zero items or sources. Before issue/submit, a Material Request, RFQ, Quotation, PO or Delivery must satisfy its required-lines business rule as applicable.
- Every `RFQItemSource` points to exactly one `RFQItem` and one `MaterialRequestItem`; one of either parent can be linked to many source allocations.
- At issuance, allocations for each RFQ item must sum to its requested quantity, and sources must be approved and belong to the RFQ's one Project.
- All allocated quantities must be positive, with compatible units/specifications. Concurrent sourcing must not exceed approved available quantities.
- Purchase Order supplier, RFQ, quotation and quotation item relationships must agree. Supplier permissions must be checked in the backend.
- The **cancellation/release-of-allocation policy, approval revision strategy, currency, and status transitions** remain open Step 3 audit decisions; the diagram does not silently decide them.

**Status:** Logical ERD revision v0.2 for audit remediation. It is not a final database migration or proof of runtime constraint enforcement.
