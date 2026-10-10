# BuildPro — Data Dictionary (Step 3.5)

**Status:** Logical design draft v0.1 · **Scope:** 31 entities from `docs/design/ERD.puml` · **Project:** BuildPro

This document defines the fields, logical types, key/nullability rules, and intended meaning of the entities in the Step 3.4 logical ERD. It is an **analysis/design artifact**, not yet a SQL migration or an implementation commitment to any database engine.

## Source of truth and modeling conventions

- **Source baseline:** `DOMAIN_MODEL.md`, `ENTITY_RELATIONSHIPS.md`, and `ERD.puml` (logical ERD v0.1).
- **PK** = primary key; **FK** = foreign key; **PK/FK** = junction-table key; **—** = ordinary field; **logical reference** = not a native FK.
- **Nullability:** **No** means mandatory in the logical ERD (shown with `*`); **Yes** means optional until stricter status-specific rules are applied. An `FK` field can still be nullable.
- **Logical types:** `UUID`, `string`, `text`, `enum`, `int`, `decimal`, `boolean`, `date`, `datetime`. Database-specific types, lengths, decimal precision, and timezone handling must be finalized before migrations. Use fixed-precision decimal for quantities and money, never binary floating-point.
- **Time:** store event timestamps in UTC; present in user-local time. `date` is a calendar date without a time zone.
- **Records in Draft:** a draft may have zero line items before submission; issued RFQs, submitted Material Requests, and issued POs require at least one valid line where applicable.
- **Proposed constraints** listed below are preliminary rules to validate in Step 3.6. Some cannot be enforced by foreign keys alone and require transactional backend checks.

## Critical approved procurement design

1. Every RFQ belongs to **exactly one Project** (`RFQ.project_id` is required).
2. An RFQ may consolidate **multiple approved Material Requests**, but **all must belong to the RFQ's Project**.
3. An approved Material Request may contribute portions of its lines to multiple RFQs; `RFQItemSource.allocated_quantity` records each sourced quantity.
4. An RFQ can be invited to **one or multiple Suppliers**; competing supplier quotations remain private.
5. One RFQ may produce **multiple Purchase Orders**, with **one Supplier per PO**.
6. Delivery and receiving quantities remain separate from purchased quantities and can support partial deliveries.

## Logical type mapping (illustrative only)

| Logical type | Suggested relational representation | Notes |
|---|---|---|
| `UUID` | `UUID` or fixed 16-byte identifier | Stable IDs; database-specific |
| `string` | `VARCHAR(n)` | Decide lengths after UI/API analysis |
| `text` | `TEXT` | Descriptions, comments, and content |
| `enum` | constrained string or lookup table | Confirm status codes and allowed transitions |
| `int` | integer | Whole-number counts/days |
| `decimal` | `DECIMAL(p,s)` | Different precision for quantities vs prices |
| `boolean` | boolean | Prefer explicit defaults |
| `date` | date | No time component |
| `datetime` | UTC timestamp | Store full instant; avoid ambiguous local time |

---

## Entity definitions

### 1. `Organization`

**Purpose:** Construction company or supplier organization registered in BuildPro.

**Model note:** Organization is the tenant boundary; suppliers are represented by their own organization and Supplier profile.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `organization_id` | `UUID` | No | PK | Organization identifier (tenant reference). |
| `name` | `string` | No | — | Name of organization, project, material, category, or role as applicable. |
| `organization_type` | `enum` | No | — | Organization classification such as CONSTRUCTION_COMPANY or SUPPLIER (proposed). |
| `status` | `enum` | No | — | Lifecycle state controlled by business rules; allowed values depend on entity. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |


### 2. `User`

**Purpose:** Authenticated individual operating within an organization or administering the platform.

**Model note:** Platform administrator may have no organization; ordinary business users must have one.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `user_id` | `UUID` | No | PK | User identifier or referenced user. |
| `organization_id` | `UUID` | Yes | FK | Organization identifier (tenant reference). |
| `full_name` | `string` | No | — | User display name. |
| `email` | `string` | No | — | Normalized account email; unique. |
| `password_hash` | `string` | No | — | Secure salted password hash; never a plain-text password. |
| `status` | `enum` | No | — | Lifecycle state controlled by business rules; allowed values depend on entity. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- Unique normalized email; no raw passwords.
- Business account records require an Organization; platform administrators may be organization-less.


### 3. `Role`

**Purpose:** System-wide business or platform access role.

**Model note:** Role assignment is many-to-many through UserRole; effective permissions must be checked server-side.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `role_id` | `UUID` | No | PK | Role identifier or referenced role. |
| `code` | `string` | No | — | Stable unique role code. |
| `name` | `string` | No | — | Name of organization, project, material, category, or role as applicable. |


### 4. `UserRole`

**Purpose:** Association assigning a Role to a User.

**Model note:** Composite PK prevents duplicate assignments.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `user_id` | `UUID` | No | PK/FK | User identifier or referenced user. |
| `role_id` | `UUID` | No | PK/FK | Role identifier or referenced role. |
| `assigned_at` | `datetime` | No | — | Role-assignment timestamp; stored in UTC. |

**Validation and design notes:**

- Composite primary key: `(user_id, role_id)`; no duplicate role assignment.


### 5. `Project`

**Purpose:** Construction project owned by one construction organization.

**Model note:** Every MaterialRequest and every RFQ is attached to a single Project.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `project_id` | `UUID` | No | PK | Owning Project. For RFQ, this is mandatory and defines its exclusive project scope. |
| `organization_id` | `UUID` | No | FK | Organization identifier (tenant reference). |
| `name` | `string` | No | — | Name of organization, project, material, category, or role as applicable. |
| `status` | `enum` | No | — | Lifecycle state controlled by business rules; allowed values depend on entity. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |


### 6. `ProjectMember`

**Purpose:** User membership in a particular Project.

**Model note:** Composite PK prevents duplicate project membership.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `project_id` | `UUID` | No | PK/FK | Owning Project. For RFQ, this is mandatory and defines its exclusive project scope. |
| `user_id` | `UUID` | No | PK/FK | User identifier or referenced user. |
| `joined_at` | `datetime` | No | — | Membership start timestamp; stored in UTC. |

**Validation and design notes:**

- Composite primary key: `(project_id, user_id)`.
- Validate authorized membership and organization scope.


### 7. `Task`

**Purpose:** Construction work item within a Project.

**Model note:** A task may have one assigned user under the current ERD and may lead to Material Requests.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `task_id` | `UUID` | No | PK | Optional related Task; must belong to the parent Project when present. |
| `project_id` | `UUID` | No | FK | Owning Project. For RFQ, this is mandatory and defines its exclusive project scope. |
| `assigned_to_user_id` | `UUID` | Yes | FK | Optional assignee for the Task. |
| `title` | `string` | No | — | Human-readable Task or RFQ title. |
| `status` | `enum` | No | — | Lifecycle state controlled by business rules; allowed values depend on entity. |
| `due_date` | `date` | Yes | — | Optional Task due date. |

**Validation and design notes:**

- If `assigned_to_user_id` is present, the user must be a project member (or explicitly authorized exception).


### 8. `TaskMaterialRequirement`

**Purpose:** Quantity of a material needed for a Task.

**Model note:** Task and Material relationship; requirement quantity is planning data, not an order.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `task_material_requirement_id` | `UUID` | No | PK | Task material requirement id. |
| `task_id` | `UUID` | No | FK | Optional related Task; must belong to the parent Project when present. |
| `material_id` | `UUID` | No | FK | Referenced construction Material. |
| `required_quantity` | `decimal` | No | — | Quantity needed for the Task, greater than zero. |
| `unit` | `string` | No | — | Unit used to interpret line quantities (e.g., bag, ton, m³); must be compatible with material specification. |


### 9. `MaterialCategory`

**Purpose:** Classification for catalog materials.

**Model note:** One material belongs to one category in the current ERD.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `material_category_id` | `UUID` | No | PK | Material category id. |
| `name` | `string` | No | — | Name of organization, project, material, category, or role as applicable. |


### 10. `Material`

**Purpose:** Shared construction-material reference record.

**Model note:** default_unit provides a reference unit; actual request and order lines store their unit.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `material_id` | `UUID` | No | PK | Referenced construction Material. |
| `material_category_id` | `UUID` | No | FK | Material category id. |
| `name` | `string` | No | — | Name of organization, project, material, category, or role as applicable. |
| `default_unit` | `string` | No | — | Default unit for this material in the shared catalog. |
| `specification` | `text` | Yes | — | Material specification snapshot relevant to this record. |


### 11. `Supplier`

**Purpose:** Supplier-specific organization profile.

**Model note:** Each Supplier references one Organization, uniquely.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `supplier_id` | `UUID` | No | PK | Referenced Supplier profile. |
| `organization_id` | `UUID` | No | FK | Organization identifier (tenant reference). |
| `company_name` | `string` | No | — | Supplier public company name. |
| `status` | `enum` | No | — | Lifecycle state controlled by business rules; allowed values depend on entity. |

**Validation and design notes:**

- Unique organization_id ensures one Supplier profile per supplier Organization.


### 12. `SupplierMaterial`

**Purpose:** Supplier-provided catalog listing for a Material.

**Model note:** Catalog availability is informational; binding purchase terms come from Quotations.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `supplier_material_id` | `UUID` | No | PK | Supplier material id. |
| `supplier_id` | `UUID` | No | FK | Referenced Supplier profile. |
| `material_id` | `UUID` | No | FK | Referenced construction Material. |
| `supplier_product_code` | `string` | Yes | — | Optional supplier-side product identifier. |
| `availability_status` | `enum` | Yes | — | Supplier catalog availability status; optional in draft. |
| `product_description` | `text` | Yes | — | Supplier-specific catalog description. |

**Validation and design notes:**

- A supplier/material pair generally should be unique unless explicitly supporting multiple SKUs.


### 13. `MaterialRequest`

**Purpose:** Requested materials for one Project, optionally tied to a Task.

**Model note:** Project is mandatory; task reference is optional and must belong to the same Project.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `material_request_id` | `UUID` | No | PK | Material Request identifier or referenced request. |
| `project_id` | `UUID` | No | FK | Owning Project. For RFQ, this is mandatory and defines its exclusive project scope. |
| `task_id` | `UUID` | Yes | FK | Optional related Task; must belong to the parent Project when present. |
| `requested_by_user_id` | `UUID` | No | FK | Site Engineer or authorized user who created the Material Request. |
| `status` | `enum` | No | — | Lifecycle state controlled by business rules; allowed values depend on entity. |
| `priority` | `enum` | Yes | — | Request priority; enum vocabulary to be finalized. |
| `required_date` | `date` | Yes | — | Optional requested material need date. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- Every request belongs to exactly one Project; `task_id` (if present) must belong to that Project.
- All source requests must be approved before sourcing into an RFQ.


### 14. `MaterialRequestItem`

**Purpose:** One material line on a Material Request.

**Model note:** Only approved items may become RFQ sources.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `material_request_item_id` | `UUID` | No | PK | Material Request Item identifier or referenced source item. |
| `material_request_id` | `UUID` | No | FK | Material Request identifier or referenced request. |
| `material_id` | `UUID` | No | FK | Referenced construction Material. |
| `requested_quantity` | `decimal` | No | — | Requested quantity in the line unit, greater than zero. |
| `unit` | `string` | No | — | Unit used to interpret line quantities (e.g., bag, ton, m³); must be compatible with material specification. |
| `specification` | `text` | Yes | — | Material specification snapshot relevant to this record. |

**Validation and design notes:**

- Quantity must be positive.
- Request item material/unit/specification must remain compatible when sourced into an RFQ.


### 15. `MaterialRequestDecision`

**Purpose:** Manager approval or rejection entry in request decision history.

**Model note:** Supports approve/reject/modification-requested actions and audit trail.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `material_request_decision_id` | `UUID` | No | PK | Material request decision id. |
| `material_request_id` | `UUID` | No | FK | Material Request identifier or referenced request. |
| `decided_by_user_id` | `UUID` | No | FK | Manager who recorded this decision. |
| `decision` | `enum` | No | — | Manager action: APPROVED, REJECTED, or MODIFICATION_REQUESTED (proposed values). |
| `comments` | `text` | Yes | — | Manager decision comments. |
| `decided_at` | `datetime` | No | — | Decision timestamp; stored in UTC. |

**Validation and design notes:**

- Track approval and modification cycles without overwriting decision history.


### 16. `RFQ`

**Purpose:** Request for Quotation created by Procurement for exactly one Project.

**Model note:** May aggregate multiple approved Material Requests from that Project, and invite one or several Suppliers.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `rfq_id` | `UUID` | No | PK | RFQ identifier or referenced RFQ. |
| `project_id` | `UUID` | No | FK | Owning Project. For RFQ, this is mandatory and defines its exclusive project scope. |
| `created_by_user_id` | `UUID` | No | FK | User who created this record. |
| `title` | `string` | No | — | Human-readable Task or RFQ title. |
| `status` | `enum` | No | — | Lifecycle state controlled by business rules; allowed values depend on entity. |
| `submission_deadline` | `datetime` | No | — | RFQ offer deadline; should be after creation time. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- `project_id` is NOT NULL; an RFQ may not combine requests across Projects.
- Issued RFQs require at least one RFQItem and one RFQSupplier.
- For published RFQs, changing `project_id` is forbidden.


### 17. `RFQMaterialRequest`

**Purpose:** Header-level link between an RFQ and one source Material Request.

**Model note:** Potentially redundant with RFQItemSource; both must remain synchronized if both are stored.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `rfq_id` | `UUID` | No | PK/FK | RFQ identifier or referenced RFQ. |
| `material_request_id` | `UUID` | No | PK/FK | Material Request identifier or referenced request. |
| `linked_at` | `datetime` | No | — | Time request was associated with RFQ; stored in UTC. |

**Validation and design notes:**

- Composite PK `(rfq_id, material_request_id)`.
- Every linked request must be APPROVED and satisfy `MaterialRequest.project_id = RFQ.project_id`.
- If stored, maintain consistency with the request items behind RFQItemSource. Consider deriving this table at ERD finalization.


### 18. `RFQItem`

**Purpose:** Consolidated material line presented to invited Suppliers in an RFQ.

**Model note:** One RFQItem can aggregate quantities from multiple MaterialRequestItems.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `rfq_item_id` | `UUID` | No | PK | RFQ Item identifier or referenced RFQ line. |
| `rfq_id` | `UUID` | No | FK | RFQ identifier or referenced RFQ. |
| `material_id` | `UUID` | No | FK | Referenced construction Material. |
| `requested_quantity` | `decimal` | No | — | Requested quantity in the line unit, greater than zero. |
| `unit` | `string` | No | — | Unit used to interpret line quantities (e.g., bag, ton, m³); must be compatible with material specification. |
| `required_delivery_date` | `date` | Yes | — | Optional date RFQ item is required on site. |
| `specification` | `text` | Yes | — | Material specification snapshot relevant to this record. |

**Validation and design notes:**

- Requested quantity must be positive.
- On issue, allocated quantities from RFQItemSource must sum to the RFQItem requested quantity.


### 19. `RFQItemSource`

**Purpose:** Item-level allocation from a MaterialRequestItem into an RFQItem.

**Model note:** allocated_quantity preserves source quantities for multi-request RFQs.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `rfq_item_id` | `UUID` | No | PK/FK | RFQ Item identifier or referenced RFQ line. |
| `material_request_item_id` | `UUID` | No | PK/FK | Material Request Item identifier or referenced source item. |
| `allocated_quantity` | `decimal` | No | — | Quantity from the source request item allocated to the RFQ Item; must be greater than zero. |

**Validation and design notes:**

- Composite PK `(rfq_item_id, material_request_item_id)`; prevent duplicate source allocations.
- Allocated quantity must be positive and total sourcing across RFQs must not exceed approved outstanding source quantity.
- The source MaterialRequest belongs to `RFQ.project_id`; material/specification/unit must be compatible.


### 20. `RFQSupplier`

**Purpose:** Supplier invitation to a particular RFQ.

**Model note:** Must contain one or more suppliers before an RFQ is issued.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `rfq_id` | `UUID` | No | PK/FK | RFQ identifier or referenced RFQ. |
| `supplier_id` | `UUID` | No | PK/FK | Referenced Supplier profile. |
| `invited_at` | `datetime` | No | — | Invitation timestamp; stored in UTC. |
| `invitation_status` | `enum` | No | — | RFQ supplier invitation lifecycle state. |

**Validation and design notes:**

- Composite PK `(rfq_id, supplier_id)`; invitations must be unique.
- An issued RFQ requires at least one invited Supplier.


### 21. `Quotation`

**Purpose:** Supplier proposal in response to an RFQ.

**Model note:** RFQ and Supplier pair must be an invited RFQSupplier; only one active quotation per pair.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `quotation_id` | `UUID` | No | PK | Quotation identifier or referenced Quotation. |
| `rfq_id` | `UUID` | No | FK | RFQ identifier or referenced RFQ. |
| `supplier_id` | `UUID` | No | FK | Referenced Supplier profile. |
| `status` | `enum` | No | — | Lifecycle state controlled by business rules; allowed values depend on entity. |
| `payment_terms` | `text` | Yes | — | Supplier payment terms. |
| `submitted_at` | `datetime` | Yes | — | Quotation submission timestamp; null while quotation is draft. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- One active Quotation per `(rfq_id, supplier_id)` (unique with appropriate status handling).
- Supplier must exist in `RFQSupplier`; RFQ may be quoted only before its deadline, subject to workflow rules.


### 22. `QuotationItem`

**Purpose:** Offered price and quantity for a specific RFQItem.

**Model note:** Partial offers are allowed; prevent duplicate RFQItem lines in the same Quotation.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `quotation_item_id` | `UUID` | No | PK | Quotation Item identifier or referenced offered line. |
| `quotation_id` | `UUID` | No | FK | Quotation identifier or referenced Quotation. |
| `rfq_item_id` | `UUID` | No | FK | RFQ Item identifier or referenced RFQ line. |
| `offered_quantity` | `decimal` | No | — | Quantity supplier offers for the RFQ line, greater than zero. |
| `unit_price` | `decimal` | No | — | Unit price of offered/ordered quantity; nonnegative, fixed decimal. |
| `estimated_delivery_days` | `int` | Yes | — | Estimated supplier lead time in days; nonnegative. |

**Validation and design notes:**

- Unique `(quotation_id, rfq_item_id)` within a supplier quotation.
- Referenced RFQItem must belong to the Quotation's RFQ.
- Quoted quantity and unit price must be nonnegative, with a positive quantity for offered lines.


### 23. `PurchaseOrder`

**Purpose:** Procurement order awarded to exactly one Supplier.

**Model note:** Must refer to the selected Quotation from its RFQ and Supplier; inherits RFQ Project.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `purchase_order_id` | `UUID` | No | PK | Purchase Order identifier or referenced order. |
| `rfq_id` | `UUID` | No | FK | RFQ identifier or referenced RFQ. |
| `quotation_id` | `UUID` | No | FK | Quotation identifier or referenced Quotation. |
| `supplier_id` | `UUID` | No | FK | Referenced Supplier profile. |
| `created_by_user_id` | `UUID` | No | FK | User who created this record. |
| `po_number` | `string` | No | — | Unique business-facing purchase-order number. |
| `status` | `enum` | No | — | Lifecycle state controlled by business rules; allowed values depend on entity. |
| `ordered_at` | `datetime` | No | — | PO issue timestamp; stored in UTC. |

**Validation and design notes:**

- `po_number` unique.
- RFQ, quotation, and supplier must be consistent; the quotation must belong to the same RFQ and Supplier.
- Inherit project context from RFQ; do not allocate to another Project.


### 24. `PurchaseOrderItem`

**Purpose:** Purchased quantity and price for an awarded QuotationItem.

**Model note:** Each purchased item must trace to a line on the PO's selected Quotation.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `purchase_order_item_id` | `UUID` | No | PK | Purchase Order Item identifier or referenced ordered line. |
| `purchase_order_id` | `UUID` | No | FK | Purchase Order identifier or referenced order. |
| `quotation_item_id` | `UUID` | No | FK | Quotation Item identifier or referenced offered line. |
| `ordered_quantity` | `decimal` | No | — | Quantity awarded in this PO line, greater than zero. |
| `unit_price` | `decimal` | No | — | Unit price of offered/ordered quantity; nonnegative, fixed decimal. |

**Validation and design notes:**

- Must refer to a QuotationItem from the associated PO Quotation.
- PO line ordered quantity must not exceed quantity awarded under applicable sourcing rule.


### 25. `Delivery`

**Purpose:** Physical shipment related to one Purchase Order.

**Model note:** One PO may have multiple deliveries, including partial deliveries.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `delivery_id` | `UUID` | No | PK | Delivery identifier or referenced shipment. |
| `purchase_order_id` | `UUID` | No | FK | Purchase Order identifier or referenced order. |
| `status` | `enum` | No | — | Lifecycle state controlled by business rules; allowed values depend on entity. |
| `expected_delivery_date` | `date` | Yes | — | Optional expected shipment arrival date. |
| `dispatched_at` | `datetime` | Yes | — | Time delivery was dispatched; nullable until dispatched. |
| `delivered_at` | `datetime` | Yes | — | Time delivery reached site; nullable until delivered. |

**Validation and design notes:**

- Must refer to one PO; project is derived from PurchaseOrder → RFQ.
- Multiple deliveries per PO are supported.


### 26. `DeliveryItem`

**Purpose:** Quantity shipped/received/accepted against a PurchaseOrderItem.

**Model note:** Operational receiving quantities must be kept separate from ordered quantities.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `delivery_item_id` | `UUID` | No | PK | Delivery Item identifier or referenced shipment line. |
| `delivery_id` | `UUID` | No | FK | Delivery identifier or referenced shipment. |
| `purchase_order_item_id` | `UUID` | No | FK | Purchase Order Item identifier or referenced ordered line. |
| `shipped_quantity` | `decimal` | No | — | Quantity listed as shipped, greater than zero. |
| `received_quantity` | `decimal` | Yes | — | Physical quantity received; nullable until receiving; zero or more. |
| `accepted_quantity` | `decimal` | Yes | — | Quantity accepted at the site; nullable until receiving; between zero and received quantity. |
| `received_by_user_id` | `UUID` | Yes | FK | Site Engineer who recorded site receipt. |
| `received_at` | `datetime` | Yes | — | Time delivery item was recorded as received; nullable until receipt. |

**Validation and design notes:**

- Referenced PO item must belong to the Delivery's PurchaseOrder.
- Do not overwrite PO ordered quantity with physical receipt values.
- `accepted_quantity <= received_quantity`; missing values remain NULL until receipt.


### 27. `DeliveryDiscrepancy`

**Purpose:** Shortage, damage, incorrect material, rejection, or quality issue for a DeliveryItem.

**Model note:** May include attachment link and reporting engineer.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `discrepancy_id` | `UUID` | No | PK | Discrepancy id. |
| `delivery_item_id` | `UUID` | No | FK | Delivery Item identifier or referenced shipment line. |
| `reported_by_user_id` | `UUID` | No | FK | Site Engineer or authorized user who reported the issue. |
| `discrepancy_type` | `enum` | No | — | Short, damaged, incorrect, rejected, or quality issue; vocabulary to be finalized. |
| `affected_quantity` | `decimal` | No | — | Quantity affected by discrepancy, greater than zero. |
| `description` | `text` | Yes | — | Long-form description/issue details. |
| `attachment_url` | `string` | Yes | — | Optional reference to supporting photo or document (requires secure access). |
| `reported_at` | `datetime` | No | — | Time discrepancy was reported; stored in UTC. |

**Validation and design notes:**

- Reported quantity should be positive and reconcilable with the related delivery item.
- Attachment references must be access-controlled.


### 28. `Conversation`

**Purpose:** Project-scoped communication thread for authorized users.

**Model note:** context_type/context_id are logical polymorphic references, NOT database foreign keys.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `conversation_id` | `UUID` | No | PK | Conversation identifier or referenced thread. |
| `project_id` | `UUID` | No | FK | Owning Project. For RFQ, this is mandatory and defines its exclusive project scope. |
| `created_by_user_id` | `UUID` | No | FK | User who created this record. |
| `context_type` | `enum` | No | — | Type of business context for a Conversation (e.g. RFQ, PO, Project). |
| `context_id` | `UUID` | Yes | FK | Optional business-context record UUID; polymorphic logical reference, NOT an FK. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- `project_id` is mandatory under current logical ERD.
- `context_type` plus `context_id` is a polymorphic link, not a database FK; validate context and Project in backend.


### 29. `ConversationParticipant`

**Purpose:** Membership of a User in a Conversation.

**Model note:** Composite PK prevents duplicate participants.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `conversation_id` | `UUID` | No | PK/FK | Conversation identifier or referenced thread. |
| `user_id` | `UUID` | No | PK/FK | User identifier or referenced user. |
| `joined_at` | `datetime` | No | — | Membership start timestamp; stored in UTC. |

**Validation and design notes:**

- Composite PK `(conversation_id, user_id)`; only approved participants may read or send.


### 30. `Message`

**Purpose:** Individual message in a Conversation.

**Model note:** Sender must be an authorized active participant.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `message_id` | `UUID` | No | PK | Unique Message identifier. |
| `conversation_id` | `UUID` | No | FK | Conversation identifier or referenced thread. |
| `sender_user_id` | `UUID` | No | FK | User who sent the message. |
| `content` | `text` | No | — | Message body or notification text. |
| `sent_at` | `datetime` | No | — | Message send timestamp; stored in UTC. |

**Validation and design notes:**

- Sender must be a participant of the conversation and authorized for its Project.


### 31. `Notification`

**Purpose:** System-generated notification delivered to a User.

**Model note:** A notification is not a chat message and is visible only to its recipient.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `notification_id` | `UUID` | No | PK | Unique Notification identifier. |
| `recipient_user_id` | `UUID` | No | FK | User receiving this notification. |
| `notification_type` | `enum` | No | — | Notification event category. |
| `content` | `text` | No | — | Message body or notification text. |
| `is_read` | `boolean` | Yes | — | Whether recipient has read the notification; default false. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- `is_read` defaults to false (recommended).
- Recipient-only access; linked business context requires permission checks.


---

## Relationship and data-integrity checklist

| Relationship or rule | Needed enforcement |
|---|---|
| Organization → Project | `Project.organization_id` must reference an Organization authorized to own construction Projects. |
| User ↔ Role / Project | Composite junction keys prevent duplicates; project membership must respect company boundaries. |
| Task → MaterialRequest | Non-null Project always; optional Task must be in the same Project. |
| MaterialRequest → RFQ | Project match, approved source, and remaining eligible quantity check before writing junctions. |
| RFQ ↔ MaterialRequest | `RFQMaterialRequest` is a header-level junction; consistent with RFQItemSource if retained. |
| RFQItem ↔ MaterialRequestItem | Allocation quantity and material/unit matching, with cross-project check. |
| RFQ ↔ Supplier | Only RFQSupplier-invited suppliers may submit Quotations. |
| Quotation → QuotationItem | Every quotation line must refer to an RFQItem of its Quotation's RFQ; no duplicate item per Quotation. |
| PO → Quotation | Supplier and RFQ must agree across PO, Quotation, and every PO Item. |
| DeliveryItem → PO Item | PO Item must belong to Delivery's PO; partial receipts and discrepancy reports must be consistent. |
| Conversation → Project / context | Resolve authorized business context and prevent cross-project access. |

## Recommended indexes and uniqueness candidates

These are **candidates**, not yet committed database constraints.

| Entity | Candidate index / uniqueness | Reason |
|---|---|---|
| User | `UNIQUE(normalized_email)` | Login identity |
| Role | `UNIQUE(code)` | Stable role lookup |
| UserRole | `PRIMARY KEY(user_id, role_id)` | Prevent duplicate role assignments |
| ProjectMember | `PRIMARY KEY(project_id, user_id)` | Prevent duplicate project membership |
| Supplier | `UNIQUE(organization_id)` | One supplier profile per supplier organization |
| SupplierMaterial | `INDEX(supplier_id, material_id)` | Catalog lookup; decide whether multiple supplier SKUs are allowed |
| MaterialRequest | `INDEX(project_id, status)` | Manager/project request screens |
| RFQ | `INDEX(project_id, status, submission_deadline)` | Project-scoped RFQ dashboards |
| RFQMaterialRequest | `PRIMARY KEY(rfq_id, material_request_id)` | Source-request link uniqueness |
| RFQItemSource | `PRIMARY KEY(rfq_item_id, material_request_item_id)` | Source-item link uniqueness |
| RFQSupplier | `PRIMARY KEY(rfq_id, supplier_id)` | Invitation uniqueness |
| Quotation | `INDEX(rfq_id, supplier_id, status)` | Supplier responses; enforce one active quotation per pair |
| QuotationItem | `UNIQUE(quotation_id, rfq_item_id)` | Prevent duplicate quote lines |
| PurchaseOrder | `UNIQUE(po_number)` | Business order identity |
| Delivery | `INDEX(purchase_order_id, status)` | PO shipping status |
| DeliveryItem | `INDEX(delivery_id, purchase_order_item_id)` | Receiving checks |
| Notification | `INDEX(recipient_user_id, is_read, created_at)` | Efficient user inbox |
| Message | `INDEX(conversation_id, sent_at)` | Thread pagination |

## Status-specific nullability and state transitions

The logical ERD marks fields with `*` as always required. Some otherwise-nullable fields become **required after a business event**:

- Submitted Quotation → `submitted_at` must be present.
- Received Delivery Item → `received_quantity`, `accepted_quantity`, `received_by_user_id`, and `received_at` should be present.
- Dispatched Delivery → `dispatched_at` must be present; Delivered status may require `delivered_at`.
- RFQ issued for supplier response → submission deadline in the future and at least one invited Supplier / RFQ Item.
- A published Purchase Order must contain at least one PurchaseOrderItem and valid selected Quotation.

**Status/enum vocabularies still require review:** `Organization.organization_type`, each `status`, RFQSupplier `invitation_status`, MaterialRequest `priority`, MaterialRequestDecision `decision`, DeliveryDiscrepancy `discrepancy_type`, Conversation `context_type`, and Notification `notification_type`.

## Known gaps to reconcile before schema generation

1. **Redundant header-level linkage:** `RFQMaterialRequest` can be derived from `RFQItemSource → MaterialRequestItem → MaterialRequest`. Keep both only with a deliberate synchronization strategy; otherwise remove/derive it and revise ERD and Domain Model together.
2. **Tenant boundary:** Ordinary Users/Projects share an Organization, but `User.organization_id` is nullable for platform admins. Authorization must prevent cross-company access to data, RFQs, quotations, and project conversations.
3. **Multi-request RFQ quantity consistency:** Enforce summation of source allocations and the approved outstanding source quantity, using transactions/locking to prevent concurrent oversourcing.
4. **Project isolation cannot be guaranteed by a simple FK alone:** Verify `MaterialRequest.project_id = RFQ.project_id` for every linked request. A composite-key design or backend transactional checks are needed.
5. **Supplier-side invitation integrity:** An invited `(rfq_id, supplier_id)` must exist for every submitted Quotation, and only one active quotation per invitation should be allowed.
6. **PO supplier consistency:** Revalidate PO `rfq_id`, `quotation_id`, `supplier_id` and purchased `quotation_item_id` all correspond to the awarded supplier offer.
7. **Currency and quantity units:** The logical ERD has `unit` and `unit_price` but no transaction currency. Decide on monetary currency representation, precision, and whether unit conversions are allowed before SQL migration.
8. **Order/receipt auditing:** Review whether shipment planning and site-receiving event history require a separate Receiving entity; current ERD records receipt on DeliveryItem.
9. **Draft-only `NULL` values:** Finalize when fields become mandatory at workflow transitions; database `NOT NULL` constraints alone cannot model all draft/submitted differences.
10. **Polymorphic message context:** `Conversation.context_id` is not a true FK. Use strict backend validation or model explicit typed associations before production implementation.
11. **Project-scoped procurement:** Document how Supplier quotations and deliveries link to the RFQ Project, without letting one PO cross Projects.
12. **Approval lifecycle:** Review whether request resubmission requires versioning or whether decision history alone sufficiently preserves the approved request snapshot.

## Step 3 acceptance criteria

- [ ] All 31 ERD entities are represented in this Data Dictionary.
- [ ] Field names, types, key markers and baseline nullability match `ERD.puml`.
- [ ] All RFQs have exactly one Project, and all linked source requests are in that Project.
- [ ] Item-level source allocation is auditable and prevents double-sourcing.
- [ ] Quotations and POs are consistent with supplier invitations and awarded lines.
- [ ] Partial deliveries and receiving quantities can be reconciled.
- [ ] Approved design decisions and status rules are reflected in the final ERD.
- [ ] Step 3.6 constraints are documented and verified before database implementation.

**Next:** Step 3.6 — `docs/design/DATABASE_RULES_AND_CONSTRAINTS.md`.
