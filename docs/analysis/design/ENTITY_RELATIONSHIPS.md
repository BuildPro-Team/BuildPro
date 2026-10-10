# BuildPro Entity Relationships

This document defines the main relationships and cardinalities between the BuildPro domain entities.

The purpose of this document is to validate the domain structure before creating the Entity Relationship Diagram (ERD) and detailed database schema.

A major procurement rule in BuildPro is that **each RFQ belongs to exactly one Project**. An RFQ may combine materials from multiple approved Material Requests **only when all requests belong to that same Project**. An RFQ may be sent to one or multiple Suppliers and may generate multiple Purchase Orders.

---

## Relationship Legend

| Symbol | Meaning |
|---|---|
| 1 : 1 | One-to-One |
| 1 : N | One-to-Many |
| N : M | Many-to-Many |
| Junction | Intermediate entity used to resolve a Many-to-Many relationship |

---

# 1. Organization and User Relationships

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| Organization | 1 : N | User | One organization may contain multiple users. |
| User | N : M | Role | A user may have multiple roles and a role may be assigned to multiple users. |
| User | 1 : N | UserRole | A user may have multiple role assignments. |
| Role | 1 : N | UserRole | One role may be assigned to multiple users. |

`UserRole` resolves the Many-to-Many relationship between `User` and `Role`.

```text
User
  |
  └── UserRole
         |
         └── Role
```

---

# 2. Project Relationships

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| Organization | 1 : N | Project | One construction organization may manage multiple projects. |
| Project | N : M | User | Multiple users may participate in multiple projects. |
| Project | 1 : N | ProjectMember | A project may contain multiple project members. |
| User | 1 : N | ProjectMember | A user may participate in multiple projects. |
| Project | 1 : N | Task | A project may contain multiple tasks. |

`ProjectMember` resolves the Many-to-Many relationship between `Project` and `User`.

```text
Project
   |
   └── ProjectMember
            |
            └── User
```

---

# 3. Task and Material Relationships

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| Project | 1 : N | Task | A project may contain multiple construction tasks. |
| Task | N : M | Material | A task may require multiple materials and a material may be required by multiple tasks. |
| Task | 1 : N | TaskMaterialRequirement | A task may contain multiple material requirements. |
| Material | 1 : N | TaskMaterialRequirement | A material may be required by multiple tasks. |
| MaterialCategory | 1 : N | Material | One category may contain multiple materials. |

`TaskMaterialRequirement` resolves the Many-to-Many relationship between `Task` and `Material`.

Example:

```text
Task:
Ground Floor Concrete
        ↓
Task Material Requirements
        ↓
Cement — 500 Bags
Steel — 3 Tons
Sand — 20 m³
```

---

# 4. Supplier Catalog Relationships

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| Supplier | N : M | Material | A supplier may provide multiple materials and a material may be provided by multiple suppliers. |
| Supplier | 1 : N | SupplierMaterial | A supplier may maintain multiple catalog entries. |
| Material | 1 : N | SupplierMaterial | A material may appear in multiple supplier catalogs. |

`SupplierMaterial` resolves the Many-to-Many relationship between `Supplier` and `Material`.

```text
Supplier
    |
    └── SupplierMaterial
              |
              └── Material
```

Supplier catalog information may include:

- Availability
- Supplier product code
- Brand
- Description
- Material specification

Final procurement prices should normally be stored in Quotations rather than treated as fixed catalog prices.

---

# 5. Material Request Relationships

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| Project | 1 : N | MaterialRequest | Every Material Request belongs to exactly one Project; a Project may have many requests. |
| Task | 1 : N | MaterialRequest | A task may generate multiple Material Requests. |
| User | 1 : N | MaterialRequest | A Site Engineer may create multiple Material Requests. |
| MaterialRequest | 1 : N | MaterialRequestItem | A Material Request contains one or more requested materials. |
| Material | 1 : N | MaterialRequestItem | A material may appear in multiple Material Requests. |
| MaterialRequest | 1 : N | MaterialRequestDecision | A Material Request may have multiple decisions during its lifecycle. |
| User | 1 : N | MaterialRequestDecision | A Manager may make multiple Material Request decisions. |

The relationship between `Task` and `MaterialRequest` is optional because a Material Request may be created directly for a Project without being associated with a specific Task. If a Task is selected, that Task must belong to the same Project as the Material Request.

```text
Project
   ↓
Task (Optional)
   ↓
Material Request
   ↓
Material Request Items
```

---

# 6. Material Request Approval Relationships

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| MaterialRequest | 1 : N | MaterialRequestDecision | A request may receive multiple decisions over time. |
| User | 1 : N | MaterialRequestDecision | A Manager may make multiple decisions. |

Possible Material Request decisions include:

- Approved
- Rejected
- Modification Requested

Only approved Material Requests may be included in the procurement process.

---

# 7. RFQ and Material Request Relationships

BuildPro allows one RFQ to combine materials from multiple approved Material Requests **within a single Project**. Each RFQ has exactly one owning Project, and the Project must be selected when the RFQ is created.

Therefore:

```text
Material Request 1 ─┐
Material Request 2 ─┼──> RFQ
Material Request 3 ─┘
```

An approved Material Request may also contribute to more than one RFQ when necessary.

Therefore the relationship between `MaterialRequest` and `RFQ` is Many-to-Many.

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| Project | 1 : N | RFQ | Every RFQ belongs to exactly one Project; a Project may have multiple RFQs. |
| MaterialRequest | N : M | RFQ | An RFQ may combine approved Material Requests from its own Project only; one request may contribute to several RFQs within that Project. |
| MaterialRequest | 1 : N | RFQMaterialRequest | A Material Request may be linked to multiple RFQs. |
| RFQ | 1 : N | RFQMaterialRequest | An RFQ may contain materials originating from multiple Material Requests. |

`RFQMaterialRequest` resolves the Many-to-Many relationship. Every linked `MaterialRequest.project_id` must equal the parent `RFQ.project_id`.

### RFQ Project Ownership (Approved Rule)

- `RFQ.project_id` is mandatory and identifies exactly one Project.
- All Material Requests linked through `RFQMaterialRequest` must be **approved** and must belong to `RFQ.project_id`.
- An RFQ **must not** mix requirements from different Projects, even when the Projects belong to the same Organization.
- A Material Request may contribute to multiple RFQs, but those RFQs must belong to the request's Project.
- The project association remains unchanged after the RFQ is issued. Moving an issued RFQ to another Project is not permitted.
- The backend must validate these rules transactionally when RFQ sources are created or modified; a foreign key to Project alone does not enforce cross-table project consistency.

```text
Material Request
       |
       └── RFQMaterialRequest
                   |
                   └── RFQ
```

Example:

```text
Project A
MR-001 — Cement: 500 Bags
MR-002 — Steel: 3 Tons
MR-003 — Blocks: 1000 Pieces
        ↓
RFQ-010 (Project A)
Cement — 500 Bags
Steel — 3 Tons
Blocks — 1000 Pieces
```

This allows the Procurement Officer to consolidate procurement requirements before requesting supplier quotations.

---

# 8. RFQ Item Relationships

An RFQ contains one or more RFQ Items.

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| RFQ | 1 : N | RFQItem | An RFQ contains one or more requested items. |
| Material | 1 : N | RFQItem | A material may appear in many RFQs. |

However, because an RFQ may combine several Material Requests, BuildPro must preserve traceability between the RFQ items and their original Material Request Items.

Therefore:

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| RFQItem | N : M | MaterialRequestItem | An RFQ item may combine requirements originating from multiple Material Request Items. |
| RFQItem | 1 : N | RFQItemSource | An RFQ Item may have multiple source request items. |
| MaterialRequestItem | 1 : N | RFQItemSource | A Material Request Item may contribute to one or more RFQ Items. |

`RFQItemSource` preserves procurement traceability. Each source item must belong to an approved Material Request from the **same Project** as its parent RFQ. Every source row must reference an item in the RFQ and a Material Request Item for the same material/specification and compatible unit. The allocated source quantity must be positive; the sum allocated from a Material Request Item across RFQs must not exceed its approved outstanding quantity. When `RFQMaterialRequest` is retained, its request-to-RFQ links must agree with the requests represented by `RFQItemSource`.

```text
Material Request Item
         |
         └── RFQItemSource
                  |
                  └── RFQ Item
```

Example:

```text
MR-001 → Cement 300 Bags
MR-002 → Cement 200 Bags
          ↓
RFQ Item:
Cement 500 Bags
```

The system can still identify that:

```text
300 Bags came from MR-001
200 Bags came from MR-002
```

This is important for traceability and future reporting.

---

# 9. RFQ and Supplier Relationships

An RFQ may be sent to:

- One Supplier
- Multiple Suppliers

A Supplier may receive many RFQs.

Therefore the relationship is Many-to-Many.

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| RFQ | N : M | Supplier | An RFQ may be sent to one or multiple suppliers and a supplier may receive multiple RFQs. |
| RFQ | 1 : N | RFQSupplier | An RFQ may contain multiple invited suppliers. |
| Supplier | 1 : N | RFQSupplier | A supplier may be invited to multiple RFQs. |

`RFQSupplier` resolves the Many-to-Many relationship.

```text
RFQ
 |
 └── RFQSupplier
          |
          └── Supplier
```

Example with multiple suppliers:

```text
RFQ-010
   |
   ├── Supplier A
   ├── Supplier B
   └── Supplier C
```

Example with one supplier:

```text
RFQ-011
   |
   └── Supplier A
```

BuildPro therefore supports both competitive RFQs and direct supplier RFQs.

---

# 10. Quotation Relationships

A Supplier submits a Quotation in response to an RFQ assigned to that Supplier.

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| RFQ | 1 : N | Quotation | An RFQ may receive multiple supplier quotations. |
| Supplier | 1 : N | Quotation | A supplier may submit quotations for multiple RFQs. |
| Quotation | 1 : N | QuotationItem | A quotation contains one or more quotation items. |
| RFQItem | 1 : N | QuotationItem | One RFQ item may receive offers from multiple suppliers. |

A supplier should normally have one active quotation per RFQ.

Example:

```text
RFQ-010
   |
   ├── Supplier A → Quotation A
   ├── Supplier B → Quotation B
   └── Supplier C → Quotation C
```

A quotation may cover:

- All RFQ items
- Only the items that the Supplier can provide

This allows partial supplier quotations when appropriate.

---

# 11. Quotation Comparison and Supplier Selection

Quotation comparison is based on the quotations related to the same RFQ.

The Procurement Officer may compare:

- Unit Price
- Available Quantity
- Delivery Time
- Payment Terms
- Other approved criteria

Different RFQ items may be awarded to different Suppliers.

Example:

```text
RFQ-010
Cement → Supplier A
Steel  → Supplier B
Blocks → Supplier A
```

Therefore one RFQ may result in multiple selected Suppliers.

---

# 12. Purchase Order Relationships

One RFQ may generate one or multiple Purchase Orders.

Each Purchase Order belongs to one Supplier. It inherits its Project from the RFQ: **all Purchase Orders generated from an RFQ are associated with that same Project**.

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| RFQ | 1 : N | PurchaseOrder | One RFQ may generate multiple Purchase Orders, all attributable to the RFQ's single Project. |
| Supplier | 1 : N | PurchaseOrder | A supplier may receive multiple Purchase Orders. |
| Quotation | 1 : N | PurchaseOrder | A selected quotation may contribute to one or more Purchase Orders when required. |
| PurchaseOrder | 1 : N | PurchaseOrderItem | A Purchase Order contains one or more purchased items. |
| Material | 1 : N | PurchaseOrderItem | A material may appear in many Purchase Orders. |

Example:

```text
RFQ-010
   |
   ├── PO-001 → Supplier A
   │             Cement
   │             Blocks
   │
   └── PO-002 → Supplier B
                 Steel
```

This supports BuildPro's approved rule that one RFQ may generate multiple Purchase Orders.

---

# 13. Purchase Order Item Traceability

A Purchase Order Item should maintain traceability to the selected quotation item.

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| QuotationItem | 1 : N | PurchaseOrderItem | A selected quotation item may generate a purchased item. |
| PurchaseOrder | 1 : N | PurchaseOrderItem | A Purchase Order contains one or more Purchase Order Items. |

This allows BuildPro to trace:

```text
Material Request
      ↓
RFQ Item
      ↓
Quotation Item
      ↓
Purchase Order Item
```

---

# 14. Delivery Relationships

One Purchase Order may be fulfilled through multiple deliveries. Each delivery remains traceable to the same Project through its Purchase Order and source RFQ.

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| PurchaseOrder | 1 : N | Delivery | One Purchase Order may have multiple deliveries. |
| Delivery | 1 : N | DeliveryItem | A delivery may contain multiple delivered items. |
| PurchaseOrderItem | 1 : N | DeliveryItem | A Purchase Order Item may be fulfilled across multiple deliveries. |
| DeliveryItem | 1 : N | DeliveryDiscrepancy | A delivered item may have one or more reported discrepancies. |
| User | 1 : N | DeliveryDiscrepancy | A Site Engineer may report multiple discrepancies. |

Example:

```text
PO-001
500 Cement Bags
      ↓
Delivery 1 → 200 Bags
Delivery 2 → 200 Bags
Delivery 3 → 100 Bags
```

This structure supports partial deliveries.

---

# 15. Site Receiving Relationships

The Site Engineer records the actual quantity received.

The system compares:

```text
Ordered Quantity
        vs
Received Quantity
```

For each Purchase Order Item:

```text
Ordered: 500 Bags
Delivery 1: 200
Delivery 2: 200
Total Received: 400
Remaining: 100
```

Receiving information is therefore based on Delivery Items rather than changing the original Purchase Order quantities.

---

# 16. Delivery Discrepancy Relationships

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| DeliveryItem | 1 : N | DeliveryDiscrepancy | A delivered material may have multiple identified issues. |
| User | 1 : N | DeliveryDiscrepancy | A Site Engineer may report multiple discrepancies. |

Possible discrepancy types include:

- Short Quantity
- Damaged Material
- Incorrect Material
- Rejected Material
- Quality Issue

A discrepancy remains associated with:

- Project
- Purchase Order
- Delivery
- Supplier
- Material

through its related entities.

---

# 17. Messaging Relationships

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| Conversation | N : M | User | Multiple users may participate in multiple conversations. |
| Conversation | 1 : N | ConversationParticipant | A conversation contains multiple participants. |
| User | 1 : N | ConversationParticipant | A user may participate in multiple conversations. |
| Conversation | 1 : N | Message | A conversation may contain multiple messages. |
| User | 1 : N | Message | A user may send multiple messages. |

`ConversationParticipant` resolves the Many-to-Many relationship between `Conversation` and `User`.

```text
Conversation
      |
      ├── ConversationParticipant
      |           |
      |           └── User
      |
      └── Message
```

A conversation may be associated with a business context such as:

- Project
- Material Request
- RFQ
- Purchase Order
- Delivery

---

# 18. Notification Relationships

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| User | 1 : N | Notification | A user may receive multiple notifications. |

Notifications may relate to:

- Task updates
- Material Requests
- Approval decisions
- RFQs
- Quotations
- Purchase Orders
- Deliveries
- Messages

---

# Complete Procurement Relationship Flow

```text
Project (one per RFQ)
  |
  +--> RFQ (project_id, mandatory)
  |
  +--> Task (optional)
  |       |
  +-------+
  |
  v
Material Request
  |
  ├── Material Request Items
  |
  v
Material Request Decision
  |
  |      Multiple Approved Material Requests
  |               |
  +---------------+
                  |
                  v
         RFQMaterialRequest
                  |
                  v
                 RFQ
              /       \\
             /         \\
        RFQ Items    RFQ Suppliers
            |             |
            |             v
            |          Suppliers
            |             |
            +-------- Quotations
                         |
                   Quotation Items
                         |
                         v
                 Supplier Selection
                         |
                         v
                Purchase Order(s)
                         |
                Purchase Order Items
                         |
                         v
                     Delivery
                         |
                   Delivery Items
                         |
                         v
                Delivery Discrepancy
```

---

# RFQ Aggregation Example

BuildPro may receive the following approved requests:

```text
MR-001
Project A
- Cement: 300 Bags
- Steel: 1 Ton
```

```text
MR-002
Project A
- Cement: 200 Bags
- Blocks: 500 Pieces
```

Both MR-001 and MR-002 belong to **Project A**. The Procurement Officer may therefore combine their approved material items into one RFQ for Project A.

The Procurement Officer may create:

```text
RFQ-010 (Project A only)
Cement: 500 Bags
Steel: 1 Ton
Blocks: 500 Pieces
```

The RFQ may then be sent to:

```text
Supplier A
Supplier B
Supplier C
```

or, when necessary:

```text
Supplier A only
```

Suppliers may respond with offers for all or some RFQ items.

After quotation comparison:

```text
Cement → Supplier A
Steel  → Supplier B
Blocks → Supplier A
```

BuildPro may generate Purchase Orders that remain traceable to **Project A**:

```text
PO-001 → Supplier A
- Cement
- Blocks
PO-002 → Supplier B
- Steel
```

---

# Invalid Cross-Project Example

The following combination is **not permitted**:

```text
MR-001 -> Project A -> Cement: 300 Bags (Approved)
MR-004 -> Project B -> Steel: 2 Tons (Approved)
                       |
                       v
           RFQ-010 -> Project A
```

`MR-004` cannot be included in `RFQ-010` because `Project B` differs from `RFQ-010.project_id` (`Project A`). Create a separate RFQ for Project B instead.

---

# Project Scope Validation Before ERD

| Validation | Rule | Enforcement |
|---|---|---|
| RFQ ownership | Every RFQ has exactly one non-null `project_id`. | Foreign key + NOT NULL |
| MR ownership | Every Material Request has exactly one Project. | Foreign key + NOT NULL |
| Cross-project linkage | Linked Material Requests must have the RFQ's `project_id`. | Backend transactional validation; optional composite-key design |
| Approval | Only approved request items may be sourced. | Backend business rule |
| Item provenance | `RFQItemSource` may reference only source items from the RFQ's Project. | Backend validation and integrity design |
| Quantity allocation | Source allocation must be positive and not exceed the approved outstanding quantity. | Backend validation with concurrency protection |
| Junction consistency | `RFQMaterialRequest` and `RFQItemSource` must express the same source requests when both are stored. | Backend validation; consider deriving header links from item sources at ERD stage |
| PO project traceability | A Purchase Order inherits its Project from its RFQ; no cross-project awards. | RFQ/Quotation/PO relationship validation |

---

# Important Relationship Rules

1. A User may have multiple Roles.
2. A User may participate in multiple Projects.
3. A Project may contain multiple Tasks.
4. A Task may require multiple Materials.
5. Every Material Request belongs to one Project.
6. A Material Request may optionally be linked to one Task.
7. A Material Request contains one or more Material Request Items.
8. Every Material Request must be approved before it can be used for procurement.
9. Every RFQ belongs to exactly one Project (`RFQ.project_id` is mandatory).
10. One RFQ may combine items from multiple approved Material Requests **only from the RFQ's Project**.
11. One approved Material Request may contribute to more than one RFQ when necessary.
12. RFQ source information must remain traceable to the original Material Request Items.
13. An RFQ may contain multiple RFQ Items.
14. An RFQ may be sent to one or multiple Suppliers.
15. Only Suppliers assigned to an RFQ may submit Quotations for that RFQ.
16. A Supplier may submit a partial Quotation when it cannot provide all requested items, according to system rules.
17. Competing Suppliers must not see each other's Quotations.
18. The Procurement Officer may select different Suppliers for different RFQ Items.
19. One RFQ may result in multiple Purchase Orders.
20. Each Purchase Order belongs to exactly one Supplier.
21. A Purchase Order may contain multiple Purchase Order Items.
22. Purchase Order Items should preserve traceability to the selected Quotation Items.
23. One Purchase Order may have multiple Deliveries.
24. One Purchase Order Item may be fulfilled through multiple Delivery Items.
25. Ordered quantities and received quantities must be stored and tracked separately.
26. Delivery discrepancies must remain associated with the corresponding Delivery Item.
27. Messaging must respect user and business-record permissions.
28. Notifications must only be visible to their intended users.
29. Supplier-specific commercial information must remain isolated from competing Suppliers.
30. A cross-project Material Request, RFQ Item Source, or Purchase Order association must be rejected.
