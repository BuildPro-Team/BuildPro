# BuildPro — Domain Model

**Step:** 3.1 — Domain Modeling & Database Analysis
**Status:** Revised conceptual model (Step 3.7 decisions 01–06 approved; final verification pending)
**Version:** v0.3 — approved workflow policy integration
**Scope:** 30 conceptual entities; no persisted `RFQMaterialRequest`

## 1. Purpose and design baseline

This document defines the main business concepts of BuildPro before detailed physical database design.
It is derived from the project scope, user roles, use cases, and Step 3 relationships.

**Approved rules included in this revision:**

- Each RFQ belongs to exactly **one Project**.
- One RFQ may aggregate items from **multiple approved Material Requests from that same Project**.
- A Material Request Item may contribute quantities to more than one RFQ when allowed by remaining approved quantity.
- An RFQ may be invited to **one or multiple Suppliers**, who submit their own Quotations.
- Different suppliers may be selected for different items; one RFQ may generate **multiple Purchase Orders**.
- Each Purchase Order concerns **one Supplier** and inherits its Project from its RFQ.
- One Purchase Order may be delivered in several shipments; delivered and received quantities remain distinct.
- **The only persisted RFQ-to-request provenance relation is `RFQItemSource`**. There is no `RFQMaterialRequest` table.

**Scope note:** The request-to-RFQ relationship is *derived* from item-level provenance. A Draft RFQ can exist without RFQ Items, but a saved, header-only preselection of Material Requests is not supported by this simplified MVP model.

---

## 2. Domain entities

### Identity and Organizations

#### 1. Organization

Represents a tenant organization using BuildPro. An organization is either a construction company or a material-supplier organization in the initial scope.

**Responsibilities and relationships**

- Owns its business users and, when a construction company, its Projects.
- A supplier organization may have one Supplier profile.
- Defines a tenant boundary; cross-organization data access requires an explicit business relationship.

#### 2. User

Represents an authenticated individual operating within a business organization or administering the platform.

**Responsibilities and relationships**

- Has one Organization for ordinary business accounts; platform administrators may be organization-independent.
- May be assigned multiple Roles and may participate in multiple Projects.
- Actions must be authorized server-side, including supplier-specific access.

#### 3. Role

Defines a platform or business role used to authorize actions.

**Responsibilities and relationships**

- Core roles: Project/Company Manager, Site Engineer, Procurement Officer, Supplier, System Administrator.
- Roles are reusable; a User can hold multiple roles.

#### 4. UserRole

Associates a User with a Role and supports multiple roles per user.

**Responsibilities and relationships**

- Junction entity between User and Role.
- The same role should not be assigned twice to the same user.


### Projects, Tasks, and Material Catalog

#### 5. Project

Represents a construction project belonging to one construction organization.

**Responsibilities and relationships**

- Contains Tasks, Material Requests, RFQs, and project-scoped communication.
- Every RFQ must belong to exactly one Project.
- RFQ source Material Requests cannot originate from another Project.

#### 6. ProjectMember

Records a User's authorized participation in a Project.

**Responsibilities and relationships**

- Junction entity between Project and User.
- Project membership does not grant Supplier users unrestricted access to project information.

#### 7. Task

Represents a construction activity under a single Project.

**Responsibilities and relationships**

- May be assigned to an authorized project member.
- May have TaskMaterialRequirements and associated Material Requests.
- Examples include Foundation Work and Electrical Installation.

#### 8. TaskMaterialRequirement

Represents a material and quantity required for a Task.

**Responsibilities and relationships**

- Connects Task and Material.
- Keeps the task-level planned quantity separate from requested, quoted, ordered, and received quantities.

#### 9. MaterialCategory

Classifies materials into understandable procurement categories.

**Responsibilities and relationships**

- Groups Materials for organization and search.
- Examples: Cement, Steel, Electrical, Plumbing, Finishing.

#### 10. Material

Defines a standardized construction material used by Projects and Suppliers.

**Responsibilities and relationships**

- Stores category, default unit, and optional specification.
- Appears in task requirements, material requests, supplier catalog entries, and RFQ items.
- Quantities may only be aggregated when material, units, and specifications are compatible.

#### 11. Supplier

Represents a material supplier's business profile.

**Responsibilities and relationships**

- Refers to the Supplier's Organization.
- Receives RFQ invitations, submits Quotations, receives Purchase Orders, and updates Delivery statuses.
- Supplier access is resource-based: invited RFQs, its own Quotations, its Purchase Orders/Deliveries, supplier-owned catalog/profile, and expressly authorized context messages. This does not provide broad Project access.

#### 12. SupplierMaterial

Represents a supplier-specific listing in the material catalog.

**Responsibilities and relationships**

- Connects Supplier and Material.
- May include a supplier SKU, description, and availability.
- Catalog listing or advertised availability does not replace a submitted Quotation.


### Material Requests and Approvals

#### 13. MaterialRequest

Represents a formal request for materials within one Project, usually prepared by a Site Engineer.

**Responsibilities and relationships**

- Belongs to exactly one Project; linking it to a Task is optional.
- Includes status, requester, priority, and required date.
- Requires authorized Manager approval before its items can be sourced in an issued RFQ.
- Once approved, its core material lines/quantities/specifications are immutable. Additional requirements require a new Material Request and new approval.

#### 14. MaterialRequestItem

Represents one requested material line with its original quantity, unit, and specifications.

**Responsibilities and relationships**

- Belongs to a MaterialRequest and references a Material.
- May be allocated across multiple RFQs through RFQItemSource.
- The request line's approved outstanding quantity must never be oversourced.

#### 15. MaterialRequestDecision

Records an authorized Manager's decision on a MaterialRequest.

**Responsibilities and relationships**

- Possible outcomes: Approved, Rejected, Modification Requested.
- Records the responsible User, decision time, and optional comment.
- Preserves append-only approval history. No MaterialRequestRevision entity is planned for the MVP; the approved request is immutable.


### RFQ Sourcing and Supplier Invitations

#### 16. RFQ

Represents a Request for Quotation created by a Procurement Officer for exactly one Project.

**Responsibilities and relationships**

- `project_id` is mandatory and identifies exactly one Project.
- May consolidate approved MaterialRequestItems from several MaterialRequests belonging to that same Project.
- Does not store a direct persisted RFQ-to-MaterialRequest header association.
- Derives contributing MaterialRequests by following RFQItem -> RFQItemSource -> MaterialRequestItem -> MaterialRequest.
- Has exactly one required ISO 4217 `currency_code`; linked Quotations and Purchase Orders use it without automatic FX conversion.
- May be sent to one or more Suppliers, and may produce one or more Purchase Orders.
- Cancellation is allowed only when no Purchase Order is attached; source rows remain for history but no longer reserve eligible quantities after cancellation.
- An issued RFQ requires at least one valid RFQ Item with traceable approved sources.

#### 17. RFQItem

Represents one material requirement line within an RFQ.

**Responsibilities and relationships**

- References RFQ and Material; contains requested quantity, unit, due date, and specification.
- May combine compatible quantities from several approved MaterialRequestItems.
- Source allocations are represented only by RFQItemSource.
- On issuance, the sum of source allocations must equal the RFQItem's requested quantity.

#### 18. RFQItemSource

The single authoritative persisted junction between an RFQ Item and its contributing Material Request Item.

**Responsibilities and relationships**

- Key references: `rfq_item_id` and `material_request_item_id`.
- Records `allocated_quantity` sourced from that approved request line.
- Supports one RFQ Item sourcing from several requests, and one request line contributing to several RFQs.
- Only sources from the RFQ's Project are valid; material/specification/unit compatibility is required.
- Project-to-RFQ request associations are derived from these records; **there is no RFQMaterialRequest entity/table**.
- A saved Draft RFQ may have no source lines; no independent persisted preselection of request headers is supported.

#### 19. RFQSupplier

Records each Supplier invited to participate in an RFQ.

**Responsibilities and relationships**

- Junction entity between RFQ and Supplier.
- An RFQ may have one Supplier or many; the same Supplier may be invited to many RFQs.
- Supplier access to RFQ details must be limited to the invitation.


### Quotation, Purchase Orders, and Deliveries

#### 20. Quotation

Represents an invited Supplier's commercial response to one RFQ.

**Responsibilities and relationships**

- References one RFQ and one Supplier.
- Can include offers for some or all RFQ Items.
- Each Supplier should normally have one active Quotation per RFQ. Exact withdrawal/amendment handling is an implementation detail to confirm prior to the API schema.
- Competing suppliers must not access each other's quotations.

#### 21. QuotationItem

Represents a Supplier's offered quantity, price and delivery information for one RFQ Item.

**Responsibilities and relationships**

- Belongs to one Quotation, refers to one RFQItem from the same RFQ.
- Stores offered quantity, unit price, and possible delivery lead time.
- Offered unit price is denominated in the parent RFQ currency; no automatic conversion. Physical DECIMAL precision and rounding remain implementation choices.

#### 22. PurchaseOrder

Represents an issued order to exactly one Supplier selected from a Quotation.

**Responsibilities and relationships**

- Belongs to one RFQ and one Supplier; selected Quotation must match both.
- Inherits its Project through the RFQ and cannot combine Projects.
- One RFQ may create several Purchase Orders, including different Suppliers.
- There is no additional Manager approval of Supplier selection in the approved workflow.

#### 23. PurchaseOrderItem

Represents one ordered item and commercial quantity/price snapshot in a PurchaseOrder.

**Responsibilities and relationships**

- References one selected QuotationItem from the same Quotation as its parent PO.
- Captures ordered quantity and price independently from original RFQ and Quotation line records.
- May be fulfilled in multiple deliveries.

#### 24. Delivery

Represents a shipment or delivery event against a single PurchaseOrder.

**Responsibilities and relationships**

- Each PO may have several Deliveries for partial fulfillment.
- Supplier updates shipment progress; authorized site staff record receiving information.
- Project ownership is traceable through PurchaseOrder -> RFQ -> Project.

#### 25. DeliveryItem

Represents a particular PO line included in a Delivery, including shipped and site-verified quantities.

**Responsibilities and relationships**

- References one PurchaseOrderItem from the parent Delivery's PO.
- Tracks shipped, received, and accepted quantities separately.
- Can support multiple deliveries for the same PO line.
- Only one confirmed receiving operation per DeliveryItem is supported in the MVP; confirmed receiving fields cannot be edited or overwritten through ordinary workflows.

#### 26. DeliveryDiscrepancy

Represents an identified problem with one delivered line during receiving.

**Responsibilities and relationships**

- Examples: shortage, damaged or incorrect material, rejected quantity, quality issue.
- References the DeliveryItem and reporting User; quantity, description, and possible evidence are retained.
- The supplier, Project, and PO are traceable from the DeliveryItem's related records.


### Communication and Notifications

#### 27. Conversation

Represents a project-scoped, permission-controlled thread for BuildPro users.

**Responsibilities and relationships**

- Belongs to one Project and may reference an authorized business context such as RFQ, PO, or Delivery.
- Contains ConversationParticipants and Messages.
- A context ID may be a logical polymorphic reference, not a database FK unless the design is changed.

#### 28. ConversationParticipant

Associates a User with an authorized Conversation.

**Responsibilities and relationships**

- Junction entity between User and Conversation.
- Being a Supplier user must not confer access to unrelated Project discussions.

#### 29. Message

Represents a message posted by a User within a Conversation.

**Responsibilities and relationships**

- References one Conversation and its sender.
- Stores message content and send time.
- Only authorized participants may access or send messages.

#### 30. Notification

Represents a system-generated event message directed to a User.

**Responsibilities and relationships**

- Examples: approval decision, RFQ invitation, quotation submission, PO issuance, delivery update.
- Notifications are distinct from direct human messages.
- A recipient can see only their own notifications.

---

## 3. Core domain relationships (conceptual)

```text
Organization (Construction Company)
  └── Project (exactly one owning Organization)
      ├── Task
      │   └── TaskMaterialRequirement -> Material
      ├── MaterialRequest -> MaterialRequestItem
      │   └── MaterialRequestDecision (Manager approval)
      └── RFQ (belongs to this Project only)
          ├── RFQItem
          │   └── RFQItemSource (allocated_quantity)
          │       └── MaterialRequestItem -> MaterialRequest
          │           (must belong to this same Project)
          └── RFQSupplier -> Supplier (one or more invited)

RFQ -> Quotation (supplier-specific) -> QuotationItem
    -> PurchaseOrder (one Supplier per PO; multiple POs possible)
    -> PurchaseOrderItem
    -> Delivery (multiple per PO) -> DeliveryItem
    -> DeliveryDiscrepancy

Project -> Conversation -> ConversationParticipant -> User
                        -> Message
User -> UserRole -> Role
User -> Notification
```

### 3.1 Derived RFQ ↔ Material Request association

**Do not create an `RFQMaterialRequest` entity/table.**

The Material Requests contributing to an RFQ are derived by traversing:

```text
RFQ
  └── RFQItem
       └── RFQItemSource
            └── MaterialRequestItem
                 └── MaterialRequest
```

Use a distinct set of Material Requests obtained from this path when displaying the source requests for an RFQ.
Because the source link lives at item level, the exact contributed quantity and material remain traceable.

### 3.2 Quantity consolidation example

```text
Project A
  MR-001 (APPROVED): Cement, 300 bags
  MR-002 (APPROVED): Cement, 200 bags
           │
           ▼
  RFQ-010 (Project A): Cement, 500 bags
           │
           ├── RFQItemSource -> MR-001 Cement item, allocated_quantity=300
           └── RFQItemSource -> MR-002 Cement item, allocated_quantity=200
```

Only Project A Material Request Items may contribute to `RFQ-010`. An approved Material Request from Project B cannot be linked.

### 3.3 RFQ invitation and award example

```text
RFQ-010 (Project A)
  ├── Supplier A -> Quotation A -> PO-001 (Supplier A)
  └── Supplier B -> Quotation B -> PO-002 (Supplier B)
```

A single-supplier RFQ is equally valid; issuance requires at least one invited Supplier.

---

## 4. Invariants required by this model

1. `RFQ.project_id` references one Project and must be present.
2. Every Material Request Item sourced by an RFQ is part of an approved Material Request from the same Project.
3. `RFQItemSource.allocated_quantity` is positive and records how much of a source request line contributes to an RFQ item.
4. At the time an RFQ is issued, allocated source quantities must reconcile with the RFQ item quantity; compatible units/specifications are required.
5. Concurrent allocations cannot exceed the eligible quantity of a source Material Request Item.
6. Source requests for an RFQ are **computed from RFQItemSource**, never independently stored as header links.
7. An issued RFQ needs at least one sourced RFQ item and at least one invited Supplier.
8. Only invited Suppliers may quote; other Suppliers cannot see competing Quotations.
9. Purchase Orders reference selected supplier quotations for the same RFQ and each PO has one Supplier.
10. Deliveries, accepted quantities, and discrepancies trace back to the RFQ's Project through their PO.
11. Backend/API authorization is mandatory; tenant and project membership are not interchangeable with supplier invitation permissions.

---

## 5. Approved Step 3 workflow decisions and remaining implementation details

| Decision | Approved policy | Model impact |
|---|---|---|
| D-01: Material Request Revision | Approved requests are immutable. New need/change is a new request requiring approval. | No request revision entity in MVP. |
| D-02: RFQ Cancellation | Draft or unawarded RFQ may be canceled; preserve item-source history but release effective allocations. Any PO attached blocks RFQ cancellation. | Effective quantity calculations exclude canceled RFQs; do not delete `RFQItemSource` history. |
| D-03: Currency | One currency per RFQ; no automatic FX conversion. | Required `RFQ.currency_code` (ISO 4217); quotations/POs inherit it. |
| D-04: Core State Machines | Server-validated status changes with actor checks for procurement records. | Enum codes and transition matrix are specified as implementation candidates in `STATE_TRANSITIONS.md` for final technical confirmation. |
| D-05: Receiving | One confirmed receiving per DeliveryItem. | Use the existing receipt snapshot; immutable after confirmation. |
| D-06: Supplier Access | Strict resource-based supplier authorization across organizations. | No blanket Project access from being invited to an RFQ or receiving a PO. |

**Residual implementation details, not new functional scope:** finalize exact enum identifiers and transition table, decimal precision/rounding, SupplierMaterial SKU uniqueness, quotation withdrawal/version behavior, error handling, and an administrative correction procedure for exceptional receiving mistakes. These must be resolved before executable migrations/APIs, rather than invented here.

---

## 6. Change record

| Version | Change | Reason |
|---|---|---|
| v0.2 | Defined 30 entities and removed persisted `RFQMaterialRequest` | F-01 redundancy decision |
| v0.2 | Defined `RFQItemSource` as the only source-provenance junction | Preserve item-level quantity traceability |
| v0.2 | Explicitly restricted RFQs and their source Material Requests to one Project | Approved Project-scope decision |
| v0.2 | Marked open audit decisions instead of presuming approval | Controlled Step 3 remediation |
| v0.3 | Integrated six explicitly approved business-policy decisions | Step 3.7 decision review |
