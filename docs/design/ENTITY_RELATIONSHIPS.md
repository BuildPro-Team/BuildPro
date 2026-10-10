# BuildPro Entity Relationships

**Revision:** v0.3 — Approved Step 3.7 workflow policy integration. **Status:** local documents synchronized; rendering and GitHub PR checks remain.

This document defines the main relationships and cardinalities between the BuildPro domain entities.

The purpose of this document is to validate the domain structure before creating the Entity Relationship Diagram (ERD) and detailed database schema.

A major procurement rule in BuildPro is that **each RFQ belongs to exactly one Project**. An RFQ may combine items from multiple approved Material Requests **only if all source requests belong to that same Project**. Source requests and their allocated quantities are connected through **`RFQItemSource` alone**; the request-to-RFQ relationship is derived, not independently stored. An RFQ may be sent to one or multiple Suppliers and may generate multiple Purchase Orders.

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
| Project | 1 : N | RFQ | Every RFQ belongs to exactly one Project; a Project may contain many RFQs. |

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

Each RFQ belongs to **exactly one Project**. One RFQ may consolidate one or many approved Material Requests from its own Project. An approved Material Request may contribute to multiple RFQs when its material lines are split into separate sourcing activities.

The logical `MaterialRequest` ↔ `RFQ` relationship is **Many-to-Many (derived)**. **No separate RFQ-to-MaterialRequest header junction is persisted**: the source requests are determined from item-level allocations in `RFQItemSource`.

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| Project | 1 : N | RFQ | Each RFQ has one mandatory owning Project (`RFQ.project_id`). |
| MaterialRequest | N : M (derived) | RFQ | Multiple approved requests may supply an RFQ; a request may contribute to several RFQs, all within the same Project. |
| RFQ | 1 : N | RFQItem | RFQ material requirements are represented by RFQ Items. |
| RFQItem | 1 : N | RFQItemSource | Each source allocation references one RFQ Item. |
| MaterialRequestItem | 1 : N | RFQItemSource | Each approved request line may contribute to one or more RFQs. |

### How the source-request relationship is derived

```text
RFQ
  └── RFQItem
       └── RFQItemSource (allocated_quantity)
            └── MaterialRequestItem
                 └── MaterialRequest
                      └── Project
```

To list the Material Requests contributing to an RFQ, follow that path and return the **distinct Material Requests**. This is a query/view, **not another stored entity**. A Draft RFQ with no item-source allocations does not yet have derived contributing requests.

### Project ownership (approved design decision)

- `RFQ.project_id` is required and references exactly one Project.
- Every source `MaterialRequest.project_id` **must equal** `RFQ.project_id`.
- An RFQ cannot include a request from another Project, even if both Projects belong to the same Organization.
- Source requests must be approved before their items are used in an issued RFQ.
- Issued RFQs cannot be reassigned to a different Project.
- The same-project and approval checks must be enforced during transactional source creation and RFQ issuance; an ordinary Project foreign key does not prove cross-record equality.

### Example

```text
Project A
  ├── MR-001 (Approved): Cement 500 bags
  ├── MR-002 (Approved): Steel 3 tons
  └── MR-003 (Approved): Blocks 1000 pieces
          │
          ▼
       RFQ-010 (Project A)
         ├── RFQItem: Cement 500 bags ── RFQItemSource ── MR-001/Cement
         ├── RFQItem: Steel 3 tons ──── RFQItemSource ── MR-002/Steel
         └── RFQItem: Blocks 1000 pcs ─ RFQItemSource ── MR-003/Blocks
```

The contributing requests are derived from these three source allocations. No separate request-header linkage is necessary.

---

# 8. RFQ Item Relationships

An RFQ contains material line items. An **issued** RFQ has at least one RFQ Item with valid, approved sources; a Draft RFQ may temporarily have no items or sources.

| Entity A | Relationship | Entity B | Description |
|---|---|---|---|
| RFQ | 1 : N | RFQItem | Each RFQ Item belongs to one RFQ; drafts may have zero, issued RFQs require at least one. |
| Material | 1 : N | RFQItem | The same Material may appear in different RFQs. |
| RFQItem | N : M | MaterialRequestItem | A line may combine several source request lines, and a request line may supply several RFQs. |
| RFQItem | 1 : N | RFQItemSource | One RFQ Item may have multiple allocated request sources. |
| MaterialRequestItem | 1 : N | RFQItemSource | One request line may be split across multiple RFQ Items or RFQs. |

**`RFQItemSource` is the only persisted provenance junction.** Each source row records:

- The destination `RFQItem`.
- The source `MaterialRequestItem`.
- A strictly positive `allocated_quantity`.

The system must ensure:

1. The source Material Request is approved and belongs to the RFQ's owning Project.
2. Source and destination materials, specifications, and units are compatible (or use an explicitly defined conversion).
3. When an RFQ is **issued**, the sum of `allocated_quantity` for each RFQ Item equals that item's requested quantity.
4. Active allocations against one Material Request Item do not exceed its approved outstanding quantity, including when requests are processed concurrently.
5. An allocation is unique for the same `(rfq_item_id, material_request_item_id)` pair, unless an explicit multi-allocation history model is introduced later.

Under the approved Controlled Cancellation policy, an RFQ may be canceled only while no Purchase Order is attached. The historical `RFQItemSource` rows remain stored, while canceled RFQs are excluded from effective allocated-quantity totals. This release must occur transactionally with concurrency protection.

### Quantity aggregation example

```text
Project A
  MR-001 / Cement item: 300 bags ─┐
                                   ├── RFQ-010 / Cement: 500 bags
  MR-002 / Cement item: 200 bags ─┘

RFQItemSource rows:
  (RFQ-010/Cement, MR-001/Cement, allocated_quantity=300)
  (RFQ-010/Cement, MR-002/Cement, allocated_quantity=200)
```

The contributing quantities and their original Material Requests can always be recovered from the two rows above.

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
Construction Organization
  └── Project A
      ├── MR-001 (Approved) -> MaterialRequestItems
      ├── MR-002 (Approved) -> MaterialRequestItems
      └── RFQ-010 (project_id = Project A)
          ├── RFQItem(s)
          │    └── RFQItemSource(s)
          │         └── MaterialRequestItem
          │              └── MaterialRequest (MR-001 or MR-002)
          │                  (same Project A only)
          └── RFQSupplier(s) -> Supplier(s)
                   |
                   v
             Quotations / QuotationItems
                   |
                   v
             Supplier comparison and selection
                   |
                   v
             Purchase Order(s)
              (one Supplier per PO)
                   |
                   v
             PurchaseOrderItems
                   |
                   v
             Deliveries / DeliveryItems
                   |
                   v
             Site receiving and discrepancies
```

**Source-provenance path:** `RFQ → RFQItem → RFQItemSource → MaterialRequestItem → MaterialRequest`. The owning Project of every source request must equal the RFQ's Project. There is no directly stored request-header association.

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
| Cross-project allocation | Every source request reached through `RFQItemSource` must have `project_id == RFQ.project_id`. | Transactional backend validation; optional composite-key database design |
| Approval | Only approved request items may be sourced. | Backend business rule |
| Item provenance | The contributing Material Requests are **derived** from `RFQItemSource`; no request-header junction is stored. | Database FK links for source items + backend validation |
| Quantity allocation | Every allocation is positive; on issue, source sums equal RFQ Item requested quantity, and total active allocations do not exceed approved outstanding source quantity. | `CHECK` for positivity + transactional backend validation with concurrency protection |
| Derived request association | A Draft RFQ may have no source lines; issued RFQs have at least one sourced item and invited Supplier. | State-dependent backend validation |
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
12. All RFQ source information is persisted **only** in `RFQItemSource`; the contributing Material Requests are derived by following their source items.
13. Issued RFQs must have at least one RFQ Item, and each item's source quantities must reconcile with the quantity requested.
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
30. Cross-project RFQ source allocations and Purchase Order associations must be rejected.
31. Approved Material Requests are immutable; new requirements require a new Material Request and new Manager approval.

## Approved Step 3.7 Policy Overlay

- **RFQ currency:** Every RFQ has one required `currency_code` (ISO 4217). Every linked Quotation and Purchase Order uses that same currency. No automatic currency conversion or cross-currency comparison is supported.
- **RFQ cancellation:** Cancel only if no Purchase Order exists for the RFQ. Historical allocations stay in `RFQItemSource`, but a canceled RFQ contributes zero to effective reserved quantities. Protect this calculation with an atomic transaction when reallocating request items.
- **Request immutability:** After approval, the MaterialRequest and approved MaterialRequestItem content (material, quantity, specification and unit) may not be edited; a new request requires its own approval.
- **Core state machines:** Legal statuses, transitions and actor authority are specified as a controlled backend rule. The exact proposed enum codes are documented in `STATE_TRANSITIONS.md` for technical confirmation.
- **Receiving:** Each DeliveryItem has at most one confirmed receiving snapshot. Confirmed quantity, user and time cannot be overwritten by ordinary Site Engineers or Suppliers.
- **Supplier permissions:** Supplier-user access follows explicit record linkage, not blanket Project membership. Suppliers may view invited RFQs, their own Quotations, associated POs/Deliveries, and authorized contextual messages only.

