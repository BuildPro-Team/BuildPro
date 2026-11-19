# BuildPro — Data Dictionary (Step 3.5)

**Status:** Design policy baseline v0.3 (Step 3.7 final decision sync) · **Scope:** 30 entities from `docs/design/ERD.puml` · **Project:** BuildPro

**Technical extension (2026-10-24):** The separate [authentication session field dictionary](AUTHENTICATION_SESSION_SCHEMA.md) records ADR-007's explicitly approved technical table. This business dictionary remains 30 entities / 164 logical fields; the technical fields are not silently added to that count. Backend mapping/migration evidence is linked from the separate session schema.

This document defines the fields, logical types, key/nullability rules, and intended meaning of the entities in the Step 3.4 logical ERD. It is an **analysis/design artifact**, not yet a SQL migration. The physical limits and integrity rules for `MaterialCategory` and `Material` are the separately approved [Material Catalog Database Contract](MATERIAL_CATALOG_DATABASE_CONTRACT.md); that contract does not change the logical entity or field count.

## Source of truth and modeling conventions

- **Source baseline:** corrected `DOMAIN_MODEL.md`, `ENTITY_RELATIONSHIPS.md`, and accompanying `ERD.puml` (logical ERD v0.2.1).
- **PK** = primary key; **FK** = foreign key; **PK/FK** = junction-table key; **—** = ordinary field; **logical reference** = not a native FK.
- **Nullability:** **No** means mandatory in the logical ERD (shown with `*`); **Yes** means optional until stricter status-specific rules are applied. An `FK` field can still be nullable.
- **Logical types:** `UUID`, `string`, `text`, `enum`, `int`, `decimal`, `boolean`, `date`, `datetime`. Database-specific types, lengths, decimal precision, and timezone handling must be finalized before migrations. Use fixed-precision decimal for quantities and money, never binary floating-point.
- **Time:** store event timestamps in UTC; present in user-local time. `date` is a calendar date without a time zone.
- **Records in Draft:** a draft may have zero line items before submission; issued RFQs, submitted Material Requests, and issued POs require at least one valid line where applicable.
- **Proposed constraints** listed below are preliminary rules to validate in Step 3.6. Some cannot be enforced by foreign keys alone and require transactional backend checks.

## Critical approved procurement design

1. Every RFQ belongs to **exactly one Project** (`RFQ.project_id` is required).
2. An RFQ may consolidate **multiple approved Material Requests**, but **all must belong to the RFQ's Project**.
3. An approved Material Request may contribute portions of its lines to multiple RFQs; **`RFQItemSource` is the only stored request-source junction**, and `allocated_quantity` records each sourced quantity.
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

**Entity count:** 30. **Field count:** 164, matching the accompanying logical ERD. The removed `RFQMaterialRequest` is intentionally not a persisted entity.


### 1. `Organization`

**Purpose:** Construction company or supplier organization registered in BuildPro.

**Model note:** Organization is the tenant boundary; suppliers are represented by their own organization and Supplier profile.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `organization_id` | `UUID` | No | PK | Organization identifier (tenant reference). |
| `name` | `string` | No | — | Registered legal/display name of the tenant Organization. |
| `organization_type` | `enum` | No | — | Organization classification such as CONSTRUCTION_COMPANY or SUPPLIER (proposed). |
| `status` | `enum` | No | — | Current activation status of the tenant Organization. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

### 2. `User`

**Purpose:** Authenticated individual operating within an organization or administering the platform.

**Model note:** Platform administrator may have no organization; ordinary business users must have one.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `user_id` | `UUID` | No | PK | Unique account identifier for this User. |
| `organization_id` | `UUID` | Yes | FK | Owning business Organization; nullable only for permitted platform-level administrators. |
| `full_name` | `string` | No | — | User display name. |
| `email` | `string` | No | — | Normalized account email; unique. |
| `password_hash` | `string` | No | — | Secure salted password hash; never a plain-text password. |
| `status` | `enum` | No | — | Current activation/suspension status of the User account. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- Unique normalized email; no raw passwords.
- Business account records require an Organization; platform administrators may be organization-less.

### 3. `Role`

**Purpose:** System-wide business or platform access role.

**Model note:** Role assignment is many-to-many through UserRole; effective permissions must be checked server-side.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `role_id` | `UUID` | No | PK | Unique Role identifier. |
| `code` | `string` | No | — | Stable unique role code. |
| `name` | `string` | No | — | Human-readable label for the Role. |

### 4. `UserRole`

**Purpose:** Association assigning a Role to a User.

**Model note:** Composite PK prevents duplicate assignments.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `user_id` | `UUID` | No | PK/FK | User who holds the assigned Role. |
| `role_id` | `UUID` | No | PK/FK | Role granted to that User. |
| `assigned_at` | `datetime` | No | — | Role-assignment timestamp; stored in UTC. |

**Validation and design notes:**

- Composite primary key: `(user_id, role_id)`; no duplicate role assignment.

### 5. `Project`

**Approved physical/policy refinement (2026-10-27):** [Project Management contract](PROJECT_MANAGEMENT_CONTRACT.md). The five Project and three ProjectMember logical fields remain unchanged; xmin is system concurrency metadata.

**Purpose:** Construction project owned by one construction organization.

**Model note:** Every MaterialRequest and every RFQ is attached to a single Project.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `project_id` | `UUID` | No | PK | Unique identifier of this construction Project. |
| `organization_id` | `UUID` | No | FK | Construction Organization owning this Project. |
| `name` | `string` | No | — | Project display name. |
| `status` | `enum` | No | — | Current Project lifecycle status. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

### 6. `ProjectMember`

**Purpose:** User membership in a particular Project.

**Model note:** Composite PK prevents duplicate project membership.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `project_id` | `UUID` | No | PK/FK | Project for which this User has business membership. |
| `user_id` | `UUID` | No | PK/FK | User enrolled as a Project member. |
| `joined_at` | `datetime` | No | — | Membership start timestamp; stored in UTC. |

**Validation and design notes:**

- Composite primary key: `(project_id, user_id)`.
- Validate authorized membership and organization scope.

### 7. `Task`

**Purpose:** Construction work item within a Project.

**Model note:** A task may have one assigned user under the current ERD and may lead to Material Requests.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `task_id` | `UUID` | No | PK | Unique construction Task identifier. |
| `project_id` | `UUID` | No | FK | Project containing the Task. |
| `assigned_to_user_id` | `UUID` | Yes | FK | Optional assignee for the Task. |
| `title` | `string` | No | — | Human-readable Task title. |
| `status` | `enum` | No | — | Current Task lifecycle status. |
| `due_date` | `date` | Yes | — | Optional Task due date. |

**Validation and design notes:**

- If `assigned_to_user_id` is present, the user must be a project member (or explicitly authorized exception).
- The [Task Management contract](TASK_MANAGEMENT_CONTRACT.md) records the product-approved six-field model with no priority and the `NOT_STARTED -> IN_PROGRESS -> COMPLETED` lifecycle. Independent technical/security/database approval remains pending, and this refinement is not implementation evidence.

### 8. `TaskMaterialRequirement`

**Purpose:** Quantity of a material needed for a Task.

**Model note:** Task and Material relationship; requirement quantity is planning data, not an order.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `task_material_requirement_id` | `UUID` | No | PK | Task material requirement id. |
| `task_id` | `UUID` | No | FK | Construction Task requiring this material. |
| `material_id` | `UUID` | No | FK | Material required to complete this Task. |
| `required_quantity` | `decimal` | No | — | Quantity needed for the Task, greater than zero. |
| `unit` | `string` | No | — | Server snapshot of the selected Material's `DefaultUnit`; immutable after creation. |

**Current Task requirement refinement:** The selected `material_id` and server-snapshotted `unit` are immutable after creation. The approved MVP permits only quantity updates; requirement deletion and Material replacement are excluded. See the [Task Management contract](TASK_MANAGEMENT_CONTRACT.md). These product decisions remain pending independent technical/security/database approval and are not implemented.

### 9. `MaterialCategory`

**Purpose:** Classification for catalog materials.

**Model note:** One material belongs to one category in the current ERD.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `material_category_id` | `UUID` | No | PK | Material category id. |
| `name` | `string` | No | — | Material category name; maximum 100 Unicode scalar values under the approved catalog contract. |

**Approved Material Catalog rules:** Category names are boundary-trimmed and globally unique using PostgreSQL-authoritative case-insensitive comparison. No category delete operation exists in the MVP. See the [database contract](MATERIAL_CATALOG_DATABASE_CONTRACT.md).

### 10. `Material`

**Purpose:** Shared construction-material reference record.

**Model note:** default_unit provides a reference unit; actual request and order lines store their unit.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `material_id` | `UUID` | No | PK | Unique standard Material identifier. |
| `material_category_id` | `UUID` | No | FK | Category to which this Material belongs. |
| `name` | `string` | No | — | Standard construction material name; maximum 200 Unicode scalar values. |
| `default_unit` | `string` | No | — | Case-preserving Unicode default unit; maximum 32 Unicode scalar values and no control characters. |
| `specification` | `text` | Yes | — | Optional material specification; blank normalizes to null and non-null content is limited to 2000 Unicode scalar values. |

**Approved Material Catalog rules:** Material names are unique within their Category after the shared boundary-trim and case-insensitive comparison. `default_unit` and `specification` are not part of the duplicate key. The precise normalization, FK/delete, safe-update and `xmin` concurrency rules are defined in the [Material Catalog Database Contract](MATERIAL_CATALOG_DATABASE_CONTRACT.md). EF/PostgreSQL persistence is implemented by `AddMaterialCatalog`, while `AddMaterialCatalogConcurrency` records the metadata-only shadow `xmin` mapping without adding a physical user-defined column. Conditional PATCH implements reference-safe updates for all currently implemented Material FKs; future Material-reference features must extend the fail-closed detector and its tests.

### 11. `Supplier`

**Purpose:** Supplier-specific organization profile.

**Model note:** Each Supplier references one Organization, uniquely.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `supplier_id` | `UUID` | No | PK | Unique Supplier profile identifier. |
| `organization_id` | `UUID` | No | FK | Supplier Organization represented by this profile. |
| `company_name` | `string` | No | — | Supplier-provided display name, distinct from Organization identity. |
| `status` | `enum` | No | — | `ACTIVE` or `INACTIVE` catalog lifecycle. Creation starts `ACTIVE`. This status represents catalog lifecycle only and does not represent business verification. |

**Validation and design notes:**

- Unique `organization_id` ensures one profile per Supplier Organization. Eligible users manage their own Organization's profile. See the [Supplier Catalog contract](SUPPLIER_CATALOG_CONTRACT.md) for owner and buyer permissions.

### 12. `SupplierMaterial`

**Purpose:** Supplier-provided catalog listing for a Material.

**Model note:** Catalog availability is informational; binding purchase terms come from Quotations.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `supplier_material_id` | `UUID` | No | PK | Supplier material id. |
| `supplier_id` | `UUID` | No | FK | Supplier publishing the catalog entry. |
| `material_id` | `UUID` | No | FK | Standard Material referenced by the catalog entry. |
| `supplier_product_code` | `string` | Yes | — | Optional supplier-side SKU, unique within its Supplier when supplied. |
| `availability_status` | `enum` | Yes | — | `AVAILABLE`, `UNAVAILABLE` or null for unspecified availability. |
| `product_description` | `text` | Yes | — | Supplier-specific catalog description. |

**Validation and design notes:**

- The MVP permits one listing per Supplier/Material pair. The two associations are immutable after creation. Listings retain their Material reference across availability changes and profile deactivation. DELETE is deferred. The [Supplier Catalog contract](SUPPLIER_CATALOG_CONTRACT.md) records approved product rules and pending technical constraints.

### 13. `MaterialRequest`

**Purpose:** Requested materials for one Project, optionally tied to a Task.

**Model note:** Project is mandatory; task reference is optional and must belong to the same Project.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `material_request_id` | `UUID` | No | PK | Unique Material Request identifier. |
| `project_id` | `UUID` | No | FK | Single Project owning the Material Request. |
| `task_id` | `UUID` | Yes | FK | Optional related Task; if present must belong to the Material Request Project. |
| `requested_by_user_id` | `UUID` | No | FK | Site Engineer or authorized user who created the Material Request. |
| `status` | `enum` | No | — | Current Material Request workflow state. |
| `priority` | `enum` | Yes | — | Request priority; enum vocabulary to be finalized. |
| `required_date` | `date` | Yes | — | Optional requested material need date. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- Every request belongs to exactly one Project; `task_id` (if present) must belong to that Project.
- All source requests must be approved before sourcing into an RFQ.
- **Staged physical delivery (Issue #34, PROPOSED, not approved):** the first migration creates `material_requests` without `task_id` (deferred until #23 delivers Tasks; the API accepts only `taskId: null`) and without `priority` (no approved vocabulary). Both stay in this logical model and must be added by later additive migrations. `status` is stored as `varchar(32)` with a CHECK for the five MR-D01 tokens. See [contract §11](MATERIAL_REQUEST_CONTRACT.md).

### 14. `MaterialRequestItem`

**Purpose:** One material line on a Material Request.

**Model note:** Only approved items may become RFQ sources.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `material_request_item_id` | `UUID` | No | PK | Unique source Material Request Item identifier. |
| `material_request_id` | `UUID` | No | FK | Material Request containing this requested line. |
| `material_id` | `UUID` | No | FK | Standard Material requested by this line. |
| `requested_quantity` | `decimal` | No | — | Requested quantity in the line unit, greater than zero. |
| `unit` | `string` | No | — | Unit used to interpret line quantities (e.g., bag, ton, m³); must be compatible with material specification. |
| `specification` | `text` | Yes | — | Material specification snapshot relevant to this record. |

**Validation and design notes:**

- Quantity must be positive.
- Request item material/unit/specification must remain compatible when sourced into an RFQ.
- **Issue #34 (PROPOSED, not approved):** `requested_quantity` is `numeric`, checked `> 0`, `< 10^15` and to at most 3 decimal places. `unit` is a server snapshot of the Material's `DefaultUnit` and immutable. `specification` follows the Catalog specification rules (≤ 2000 scalars, no NUL). `UNIQUE(material_request_id, material_id)` applies. See [contract §11](MATERIAL_REQUEST_CONTRACT.md).

### 15. `MaterialRequestDecision`

**Purpose:** Manager approval or rejection entry in request decision history.

**Model note:** Supports approve/reject/modification-requested actions and audit trail.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `material_request_decision_id` | `UUID` | No | PK | Material request decision id. |
| `material_request_id` | `UUID` | No | FK | Material Request being reviewed by the Manager. |
| `decided_by_user_id` | `UUID` | No | FK | Manager who recorded this decision. |
| `decision` | `enum` | No | — | Manager action: APPROVED, REJECTED, or MODIFICATION_REQUESTED (proposed values). |
| `comments` | `text` | Yes | — | Manager decision comments. |
| `decided_at` | `datetime` | No | — | Decision timestamp; stored in UTC. |

**Validation and design notes:**

- Track approval and modification cycles without overwriting decision history.

### 16. `RFQ`

**Purpose:** Request for Quotation created by Procurement for exactly one Project.

**Model note:** May aggregate items from several approved Material Requests belonging to this Project. The contributing requests are **derived via `RFQItemSource`**; there is no stored `RFQMaterialRequest` table. It may invite one or several Suppliers.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `rfq_id` | `UUID` | No | PK | Unique Request for Quotation identifier. |
| `project_id` | `UUID` | No | FK | Required owning Project; every source request must be from this Project. |
| `created_by_user_id` | `UUID` | No | FK | User who created this record. |
| `title` | `string` | No | — | RFQ title. |
| `currency_code` | `string` | No | — | Required ISO 4217 currency code for all Quotation and Purchase Order prices under this RFQ; fixed after issue; no automatic conversion. |
| `status` | `enum` | No | — | RFQ state controlled by backend transitions; exact physical enum labels to be reviewed before migration. |
| `submission_deadline` | `datetime` | No | — | RFQ offer deadline; should be after creation time. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- `project_id` is NOT NULL; an RFQ may not combine requests across Projects.
- Issued RFQs require at least one RFQItem with approved source allocations and at least one RFQSupplier.
- Contributing Material Requests are derived through RFQItem → RFQItemSource → MaterialRequestItem → MaterialRequest.
- Currency is selected when creating the RFQ, stored in `RFQ.currency_code`, and cannot change after issue. Its QuotationItem and PurchaseOrderItem prices are interpreted in this currency.
- For published RFQs, changing `project_id` is forbidden.

### 17. `RFQItem`

**Purpose:** Consolidated material line presented to invited Suppliers in an RFQ.

**Model note:** One RFQItem can aggregate quantities from multiple MaterialRequestItems.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `rfq_item_id` | `UUID` | No | PK | Unique RFQ line identifier. |
| `rfq_id` | `UUID` | No | FK | RFQ containing this requested line. |
| `material_id` | `UUID` | No | FK | Material being sourced through this RFQ Item. |
| `requested_quantity` | `decimal` | No | — | Requested quantity in the line unit, greater than zero. |
| `unit` | `string` | No | — | Unit used to interpret line quantities (e.g., bag, ton, m³); must be compatible with material specification. |
| `required_delivery_date` | `date` | Yes | — | Optional date RFQ item is required on site. |
| `specification` | `text` | Yes | — | Material specification snapshot relevant to this record. |

**Validation and design notes:**

- Requested quantity must be positive.
- On issue, allocated quantities from RFQItemSource must sum to the RFQItem requested quantity.

### 18. `RFQItemSource`

**Purpose:** Item-level allocation from a MaterialRequestItem into an RFQItem.

**Model note:** This is the **only persisted junction** connecting RFQ demand to original Material Request Items. `allocated_quantity` preserves source quantities in multi-request RFQs; source Material Requests are derived through these item links.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `rfq_item_id` | `UUID` | No | PK/FK | RFQ Item receiving an allocation from an approved source request line. |
| `material_request_item_id` | `UUID` | No | PK/FK | Approved source Material Request Item providing the allocation. |
| `allocated_quantity` | `decimal` | No | — | Quantity from the source request item allocated to the RFQ Item; must be greater than zero. |

**Validation and design notes:**

- Composite PK `(rfq_item_id, material_request_item_id)`; prevent duplicate source allocations.
- Allocated quantity must be positive and total sourcing across RFQs must not exceed approved outstanding source quantity.
- The source MaterialRequest belongs to `RFQ.project_id`; material/specification/unit must be compatible.
- A direct persisted RFQ ↔ MaterialRequest header junction is intentionally excluded.
- An RFQ saved as Draft may have zero sources; an issued RFQ must have complete allocated item sources.

### 19. `RFQSupplier`

**Purpose:** Supplier invitation to a particular RFQ.

**Model note:** Must contain one or more suppliers before an RFQ is issued.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `rfq_id` | `UUID` | No | PK/FK | RFQ for which the Supplier was invited. |
| `supplier_id` | `UUID` | No | PK/FK | Invited Supplier profile. |
| `invited_at` | `datetime` | No | — | Invitation timestamp; stored in UTC. |
| `invitation_status` | `enum` | No | — | RFQ supplier invitation lifecycle state. |

**Validation and design notes:**

- Composite PK `(rfq_id, supplier_id)`; invitations must be unique.
- An issued RFQ requires at least one invited Supplier.

### 20. `Quotation`

**Purpose:** Supplier proposal in response to an RFQ.

**Model note:** RFQ and Supplier pair must be an invited RFQSupplier; only one active quotation per pair.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `quotation_id` | `UUID` | No | PK | Quotation identifier or referenced Quotation. |
| `rfq_id` | `UUID` | No | FK | RFQ for which this Quotation is offered. |
| `supplier_id` | `UUID` | No | FK | Supplier submitting this Quotation. |
| `status` | `enum` | No | — | Current Quotation workflow state (draft, submitted, etc.; vocabulary pending approval). |
| `payment_terms` | `text` | Yes | — | Supplier payment terms. |
| `submitted_at` | `datetime` | Yes | — | Quotation submission timestamp; null while quotation is draft. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- One active Quotation per `(rfq_id, supplier_id)` (unique with appropriate status handling).
- Supplier must exist in `RFQSupplier`; RFQ may be quoted only before its deadline, subject to workflow rules.

### 21. `QuotationItem`

**Purpose:** Offered price and quantity for a specific RFQItem.

**Model note:** Partial offers are allowed; prevent duplicate RFQItem lines in the same Quotation.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `quotation_item_id` | `UUID` | No | PK | Quotation Item identifier or referenced offered line. |
| `quotation_id` | `UUID` | No | FK | Quotation identifier or referenced Quotation. |
| `rfq_item_id` | `UUID` | No | FK | RFQ line being priced by this Supplier. |
| `offered_quantity` | `decimal` | No | — | Quantity supplier offers for the RFQ line, greater than zero. |
| `unit_price` | `decimal` | No | — | Supplier-offered price per unit; transaction currency remains an open policy decision. |
| `estimated_delivery_days` | `int` | Yes | — | Estimated supplier lead time in days; nonnegative. |

**Validation and design notes:**

- Unique `(quotation_id, rfq_item_id)` within a supplier quotation.
- Referenced RFQItem must belong to the Quotation's RFQ.
- Quoted quantity and unit price must be nonnegative, with a positive quantity for offered lines.

### 22. `PurchaseOrder`

**Purpose:** Procurement order awarded to exactly one Supplier.

**Model note:** Must refer to the selected Quotation from its RFQ and Supplier; inherits RFQ Project.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `purchase_order_id` | `UUID` | No | PK | Purchase Order identifier or referenced order. |
| `rfq_id` | `UUID` | No | FK | Original RFQ from which the PO was awarded. |
| `quotation_id` | `UUID` | No | FK | Quotation identifier or referenced Quotation. |
| `supplier_id` | `UUID` | No | FK | Exactly one awarded Supplier for this PO. |
| `created_by_user_id` | `UUID` | No | FK | User who created this record. |
| `po_number` | `string` | No | — | Unique business-facing purchase-order number. |
| `status` | `enum` | No | — | Current Purchase Order lifecycle state (vocabulary pending approval). |
| `ordered_at` | `datetime` | No | — | PO issue timestamp; stored in UTC. |

**Validation and design notes:**

- `po_number` unique.
- RFQ, quotation, and supplier must be consistent; the quotation must belong to the same RFQ and Supplier.
- Inherit project context from RFQ; do not allocate to another Project.

### 23. `PurchaseOrderItem`

**Purpose:** Purchased quantity and price for an awarded QuotationItem.

**Model note:** Each purchased item must trace to a line on the PO's selected Quotation.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `purchase_order_item_id` | `UUID` | No | PK | Purchase Order Item identifier or referenced ordered line. |
| `purchase_order_id` | `UUID` | No | FK | Purchase Order identifier or referenced order. |
| `quotation_item_id` | `UUID` | No | FK | Quotation Item identifier or referenced offered line. |
| `ordered_quantity` | `decimal` | No | — | Quantity awarded in this PO line, greater than zero. |
| `unit_price` | `decimal` | No | — | Agreed unit price snapshot at PO issuance, denominated in the parent RFQ.currency_code. |

**Validation and design notes:**

- Must refer to a QuotationItem from the associated PO Quotation.
- PO line ordered quantity must not exceed quantity awarded under applicable sourcing rule.

### 24. `Delivery`

**Purpose:** Physical shipment related to one Purchase Order.

**Model note:** One PO may have multiple deliveries, including partial deliveries.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `delivery_id` | `UUID` | No | PK | Delivery identifier or referenced shipment. |
| `purchase_order_id` | `UUID` | No | FK | Purchase Order identifier or referenced order. |
| `status` | `enum` | No | — | Current shipment/delivery lifecycle state (vocabulary pending approval). |
| `expected_delivery_date` | `date` | Yes | — | Optional expected shipment arrival date. |
| `dispatched_at` | `datetime` | Yes | — | Time delivery was dispatched; nullable until dispatched. |
| `delivered_at` | `datetime` | Yes | — | Time delivery reached site; nullable until delivered. |

**Validation and design notes:**

- Must refer to one PO; project is derived from PurchaseOrder → RFQ.
- Multiple deliveries per PO are supported.

### 25. `DeliveryItem`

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


**Approved receiving policy:** Only one confirmed site-receiving event is permitted per DeliveryItem. Once confirmed, quantities, receiver, and timestamp must not be overwritten. Further shipments create new DeliveryItems.

### 26. `DeliveryDiscrepancy`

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

### 27. `Conversation`

**Purpose:** Project-scoped communication thread for authorized users.

**Model note:** context_type/context_id are logical polymorphic references, NOT database foreign keys.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `conversation_id` | `UUID` | No | PK | Conversation identifier or referenced thread. |
| `project_id` | `UUID` | No | FK | Project to which the Conversation is scoped. |
| `created_by_user_id` | `UUID` | No | FK | User who created this record. |
| `context_type` | `enum` | No | — | Type of business context for a Conversation (e.g. RFQ, PO, Project). |
| `context_id` | `UUID` | Yes | Logical reference (not FK) | Optional contextual business-object identifier, interpreted with context_type and validated in the backend; not a database foreign key. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- `project_id` is mandatory under current logical ERD.
- `context_type` plus `context_id` is a polymorphic link, not a database FK; validate context and Project in backend.

### 28. `ConversationParticipant`

**Purpose:** Membership of a User in a Conversation.

**Model note:** Composite PK prevents duplicate participants.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `conversation_id` | `UUID` | No | PK/FK | Conversation identifier or referenced thread. |
| `user_id` | `UUID` | No | PK/FK | User identifier or referenced user. |
| `joined_at` | `datetime` | No | — | Membership start timestamp; stored in UTC. |

**Validation and design notes:**

- Composite PK `(conversation_id, user_id)`; only approved participants may read or send.

### 29. `Message`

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

### 30. `Notification`

**Purpose:** System-generated notification delivered to a User.

**Model note:** A notification is not a chat message and is visible only to its recipient.

| Field | Logical type | Nullable? | Key | Description |
|---|---|---|---|---|
| `notification_id` | `UUID` | No | PK | Unique Notification identifier. |
| `recipient_user_id` | `UUID` | No | FK | User receiving this notification. |
| `notification_type` | `enum` | No | — | Notification event category. |
| `content` | `text` | No | — | Message body or notification text. |
| `is_read` | `boolean` | No | — | Recipient read state; NOT NULL with DEFAULT FALSE. |
| `created_at` | `datetime` | No | — | Creation timestamp; stored in UTC. |

**Validation and design notes:**

- `is_read` is NOT NULL and defaults to FALSE. This is adopted for the logical design (also reflected in ERD.puml v0.2.1).
- Recipient-only access; linked business context requires permission checks.


---

## Relationship and data-integrity checklist

| Relationship or rule | Needed enforcement |
|---|---|
| Organization → Project | `Project.organization_id` must reference an Organization authorized to own construction Projects. |
| User ↔ Role / Project | Composite junction keys prevent duplicates; project membership must respect company boundaries. |
| Task → MaterialRequest | Non-null Project always; optional Task must be in the same Project. |
| MaterialRequest → RFQ (derived) | No stored header link: derive requests using RFQItem → RFQItemSource → MaterialRequestItem → MaterialRequest. Sources must be approved, project-matched, and within remaining eligible quantities. |
| RFQItem ↔ MaterialRequestItem | Allocation quantity and material/unit matching, with cross-project check. |
| RFQ ↔ Supplier | Only RFQSupplier-invited suppliers may submit Quotations. |
| Quotation → QuotationItem | Every quotation line must refer to an RFQItem of its Quotation's RFQ; no duplicate item per Quotation. |
| PO → Quotation | Supplier and RFQ must agree across PO, Quotation, and every PO Item. |
| DeliveryItem → PO Item | PO Item must belong to Delivery's PO; partial receipts and discrepancy reports must be consistent. |
| Conversation → Project / context | Resolve authorized business context and prevent cross-project access. |

## Recommended indexes and uniqueness candidates

These remain candidates unless a row links an approved contract. Material Catalog rows below are approved by the [Material Catalog Database Contract](MATERIAL_CATALOG_DATABASE_CONTRACT.md), but are not implementation claims.

| Entity | Candidate index / uniqueness | Reason |
|---|---|---|
| User | `UNIQUE(email)` with canonical normalized storage | Login identity; no separate normalized_email field |
| Role | `UNIQUE(code)` | Stable role lookup |
| UserRole | `PRIMARY KEY(user_id, role_id)` | Prevent duplicate role assignments |
| ProjectMember | `PRIMARY KEY(project_id, user_id)` | Prevent duplicate project membership |
| Supplier | `UNIQUE(organization_id)` | One supplier profile per supplier organization |
| MaterialCategory | unique normalized `name` | Global case-insensitive category-name uniqueness [APPROVED] |
| Material | unique `(material_category_id, normalized name)`; index `material_category_id` | Category-scoped case-insensitive material-name uniqueness and FK/category lookup [APPROVED] |
| SupplierMaterial | `(supplier_id, material_id)` and `(supplier_id, supplier_product_code)` for a non-null SKU | [S33-03](SUPPLIER_CATALOG_CONTRACT.md#1-product-owner-decision-record-s33-01--s33-07) permits one listing per Supplier/Material pair and an optional `supplier_product_code` unique within the Supplier when supplied. PostgreSQL collation, SKU canonicalization and physical index mechanics remain subject to independent technical review and implementation tests. |
| MaterialRequest | `INDEX(project_id, status)` | Manager/project request screens |
| RFQ | `INDEX(project_id, status, submission_deadline)` | Project-scoped RFQ dashboards |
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

Project status is approved as ACTIVE/COMPLETED in the [Project contract](PROJECT_MANAGEMENT_CONTRACT.md). Task status is product-approved as `NOT_STARTED -> IN_PROGRESS -> COMPLETED` in the [Task Management contract](TASK_MANAGEMENT_CONTRACT.md), but remains pending independent technical review. The following general enum-review note applies to the other undecided business vocabularies.

**Status/enum vocabularies still require review:** `Organization.organization_type`, status vocabularies other than the Project and Task states identified above, RFQSupplier `invitation_status`, MaterialRequest `priority`, MaterialRequestDecision `decision`, DeliveryDiscrepancy `discrepancy_type`, Conversation `context_type`, and Notification `notification_type`.

## Known gaps to reconcile before schema generation

1. **Resolved — no duplicate header-level junction:** `RFQMaterialRequest` has been removed by team decision. Derive contributing Material Requests through `RFQItemSource` only; validate project and quantities transactionally.
2. **Tenant boundary:** Ordinary Users/Projects share an Organization, but `User.organization_id` is nullable for platform admins. Authorization must prevent cross-company access to data, RFQs, quotations, and project conversations.
3. **Multi-request RFQ quantity consistency:** Enforce summation of source allocations and the approved outstanding source quantity, using transactions/locking to prevent concurrent oversourcing.
4. **Project isolation cannot be guaranteed by a simple FK alone:** Verify `MaterialRequest.project_id = RFQ.project_id` for every linked request. A composite-key design or backend transactional checks are needed.
5. **Supplier-side invitation integrity:** An invited `(rfq_id, supplier_id)` must exist for every submitted Quotation, and only one active quotation per invitation should be allowed.
6. **PO supplier consistency:** Revalidate PO `rfq_id`, `quotation_id`, `supplier_id` and purchased `quotation_item_id` all correspond to the awarded supplier offer.
7. **Currency and quantity units:** Currency is explicitly stored as required `RFQ.currency_code` and inherited by the quotation and PO prices; monetary decimal precision and any unit-conversion policy still need selection before SQL migration.
8. **Order/receipt auditing:** One confirmed receipt per DeliveryItem is approved; further shipments are separate DeliveryItems. Any post-confirmation correction requires a future explicit, audited procedure.
9. **Draft-only `NULL` values:** Finalize when fields become mandatory at workflow transitions; database `NOT NULL` constraints alone cannot model all draft/submitted differences.
10. **Polymorphic message context:** `Conversation.context_id` is documented as a logical reference (not a database FK). Use strict backend validation or model explicit typed associations before production implementation.
11. **Project-scoped procurement:** Document how Supplier quotations and deliveries link to the RFQ Project, without letting one PO cross Projects.
12. **Approval lifecycle:** Approved request lines are immutable. Modifications after approval require a new Material Request; pre-approval resubmissions use decision history.
13. **Resolved — Material Catalog physical contract:** Field limits, duplicate keys, Unicode boundary trimming, delete restrictions, safe-update reference rules and `xmin` concurrency are approved in `MATERIAL_CATALOG_DATABASE_CONTRACT.md`. EF/PostgreSQL schema enforcement is implemented by `AddMaterialCatalog`; `AddMaterialCatalogConcurrency` records the metadata-only shadow `xmin` mapping, and conditional PATCH enforces reference-safe updates for all currently implemented Material FKs. Future Material-reference features must extend the fail-closed detector and its tests.

## Step 3 acceptance criteria

- [x] All 30 ERD entities are represented in this Data Dictionary.
- [x] Field names, types, key markers and baseline nullability match the accompanying `ERD.puml` v0.2.1, including the non-null read flag.
- [ ] All RFQs have exactly one Project, and all linked source requests are in that Project.
- [ ] Item-level source allocation is auditable and prevents double-sourcing.
- [ ] Quotations and POs are consistent with supplier invitations and awarded lines.
- [ ] Partial deliveries and receiving quantities can be reconciled.
- [ ] Approved design decisions and status rules are reflected in the final ERD.
- [ ] Step 3.6 constraints are documented and verified before database implementation.

**Next:** Step 3.7 Fix 05 — reconcile `docs/design/DATABASE_RULES_AND_CONSTRAINTS.md` and resolve the remaining approval/versioning, allocation-release, currency, status-transition, receiving-audit, and supplier-authorization decisions.

---

## Approved Step 3.7 policy interpretation

- **Immutability:** Approved MaterialRequest/MaterialRequestItem records cannot be edited in place; request amendments require a new request and approval.
- **Cancellation:** Canceled unawarded RFQ source allocations remain stored as history but no longer count as effective allocations. RFQs with any PO cannot be directly canceled.
- **Currency:** `RFQ.currency_code` is the single currency for all related quotation and PO price fields. No per-line currency code or conversion table is required for this MVP design. Monetary precision/rounding requires a documented choice before SQL migrations.
- **States:** Core state machines are approved; precise enum values and actor-specific transitions remain an implementation-level specification.
- **Receiving:** One confirmed receiving snapshot per DeliveryItem; immutable once confirmed.
- **Supplier rights:** No supplier Project-wide visibility is inferred; each resource is checked for invitation/ownership/participant authorization.
