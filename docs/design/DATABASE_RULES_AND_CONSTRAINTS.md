# BuildPro — Database Rules and Constraints

**Technical extensions:** ADR-007's separately approved [authentication session constraints](AUTHENTICATION_SESSION_SCHEMA.md) cover one technical table. Issue #12's approved [Material Catalog Database Contract](MATERIAL_CATALOG_DATABASE_CONTRACT.md) finalizes physical rules for two existing business entities. Neither extension changes the 30-entity logical model, and approval alone is not migration/database evidence.

**Step:** 3.6 — Domain Modeling & Database Analysis  
**Document status:** Logical business-policy baseline v0.3 — six Step 3.7 decisions and the Material Catalog database contract approved; other implementation parameters remain pending
**Applies to:** `DOMAIN_MODEL.md`, `ENTITY_RELATIONSHIPS.md`, `ERD.puml`, `DATA_DICTIONARY.md`  
**Scope:** The **30 entities** in revised `ERD.puml` and `DATA_DICTIONARY.md`, including required `RFQ.currency_code`. The baseline remains database-independent except where a separately approved technical contract explicitly selects PostgreSQL behavior; none of these rules is an executable migration.

## 1. Purpose and governing decisions

This document translates the approved BuildPro domain rules into enforceable integrity requirements. It separates **declarative database constraints** from **transactional business validation** and **authorization checks**. An application form or mobile interface must never be the only enforcement layer.

The approved sourcing model is:

1. **Each RFQ belongs to exactly one Project.** `RFQ.project_id` is mandatory.
2. One RFQ can consolidate **multiple approved Material Requests from that same Project**; cross-project aggregation is prohibited.
3. One approved Material Request can contribute to multiple RFQs; each material line's allocated quantities remain traceable **exclusively through `RFQItemSource`**. The RFQ-to-Request association is derived from these item-level sources (no persisted header link).
4. One RFQ can invite **one or more Suppliers**; competing supplier offers are confidential.
5. The Procurement Officer selects supplier(s), **without a second manager approval**. The Project/Company Manager first approves the underlying Material Requests.
6. One RFQ can generate **multiple Purchase Orders**. Each PO concerns **one Supplier** and inherits the Project from its RFQ.
7. One PO can be fulfilled through **multiple deliveries**. Ordered, shipped, physically received, and accepted quantities have different meanings.

These are business invariants, independent of the eventual choice of database engine or backend technology.

**Decision status:** Material Request immutability, controlled RFQ cancellation, single-currency-per-RFQ, core state-machine enforcement, single confirmed site receiving per DeliveryItem, and strict resource-based supplier access are **approved**. Details not specified by these choices (exact physical enum labels, monetary rounding, PO amendments and correction workflows) are not silently approved.

## 2. Enforcement levels

| Code | Layer | Appropriate controls |
|---|---|---|
| **DB** | Relational database | Primary/foreign keys, `NOT NULL`, unique/composite keys, `CHECK` constraints, indexes, transactions; optional composite foreign keys |
| **BE** | Backend/API | Authentication, RBAC, project/tenant authorization, valid record transitions, multi-table validation and domain error messages |
| **TX** | Atomic transaction / concurrency control | Validation and writes in one transaction; row locking, suitable isolation, or compare-and-swap to prevent race conditions |
| **APP** | Web/mobile user interface | Form guidance and early feedback only; **never the sole integrity or security control** |
| **OPS** | Operational safeguards | Backups, secure secrets, audit access, retention and recovery procedures |

**Implementation rule:** Whenever a rule spans multiple rows or tables, it generally needs **BE + TX**, even if some parts can also be enforced by DB constraints. Database constraints remain the final protection against invalid rows.

## 3. Common relational integrity

| ID | Rule | Enforcement |
|---|---|---|
| GEN-01 | Every persistent entity has the PK specified in `ERD.puml` and `DATA_DICTIONARY.md`. | DB |
| GEN-02 | Every declared FK references an existing parent record; optional references may be null only where allowed by the logical model. | DB |
| GEN-03 | Every required (`*`) ERD field is `NOT NULL`, except when a later agreed revision explicitly changes it. | DB |
| GEN-04 | Composite junction PKs prevent duplicate links: `UserRole(user_id, role_id)`, `ProjectMember(project_id, user_id)`, `RFQItemSource(rfq_item_id, material_request_item_id)`, `RFQSupplier(rfq_id, supplier_id)`, and `ConversationParticipant(conversation_id, user_id)`. | DB |
| GEN-05 | Money and quantities use fixed-precision decimals, never binary float. Decimal precision and unit normalization remain to be chosen before SQL migrations. | DB + BE |
| GEN-06 | Source-document identity, author, and event timestamps are preserved for audit. Use UTC timestamps; do not fabricate historical timestamps. | BE + OPS |
| GEN-07 | Prevent deletion of business records referenced by approval decisions, RFQs, quotations, POs, deliveries or discrepancies. Prefer status-based deactivation and explicit retention rules; avoid cascading business-data deletion. | DB + BE + OPS |
| GEN-08 | `status`, `decision`, `priority`, `invitation_status`, and other logical `enum` fields must use documented allowed values before migrations; validate every requested change. | DB + BE |
| GEN-09 | For issued or submitted documents, require valid child lines; drafts may legitimately contain zero lines. Child-existence requirements are checked at transition time. | BE + TX |
| GEN-10 | Changes to records that other finalized documents depend on must preserve historical meaning; prefer immutable snapshots or explicit revisions over silently modifying ordered quantities/prices. | BE + TX |

## 4. Organization, accounts, roles and project membership

**Project refinement approved 2026-10-27:** [Project contract](PROJECT_MANAGEMENT_CONTRACT.md) defines name/status, organization-wide Manager authority, membership eligibility, guarded transactions, restrictive FKs and resource revisions without changing D01–D06/SEC-08 or adding logical fields. Domain/persistence foundation does not implement HTTP resource policies.

| ID | Rule | Enforcement |
|---|---|---|
| ID-01 | `User.email` is unique after a specified normalization policy (case folding/trim; database strategy may vary). | DB + BE |
| ID-02 | `Role.code` is unique and stable. `UserRole` supports more than one Role for the same User. | DB |
| ID-03 | `Supplier.organization_id` is unique and must point to a valid Organization representing a Supplier. | DB + BE |
| ID-04 | Ordinary business users have an `organization_id`; organization-less Users are reserved for explicitly authorized platform administrators. | BE |
| ID-05 | `Project.organization_id` identifies its owning construction organization. Project members and users acting on Project data must be authorized for that organization's context. | DB + BE |
| ID-06 | `ProjectMember` is unique per `(project_id, user_id)`. Project-specific rights must be checked independently of having a system-wide Role. | DB + BE |
| ID-07 | `Task.project_id` is required. If `Task.assigned_to_user_id` is populated, the assignee must be an authorized Project member (unless a documented exception applies). | DB + BE |
| ID-08 | A suspended/inactive account cannot perform new business actions; preserving its authored historical records does not require deleting the account. | BE |
| ID-09 | RBAC is enforced on every backend endpoint and record read/write, not just by hiding web/mobile controls. Supplier procurement access follows the D06 invitation and ownership rules. Management of the Supplier's own catalog follows the [Supplier Catalog contract](SUPPLIER_CATALOG_CONTRACT.md). | BE |
| ID-10 | Cross-organization access defaults to denial. Cross-organization procurement access requires an explicit, narrowly scoped collaboration link under D06. The [S33-05 product-approved catalog exception](SUPPLIER_CATALOG_CONTRACT.md#s33-05-limited-cross-organization-discovery) allows eligible Procurement Officers in active construction companies to read only the buyer projection of active Suppliers in active Supplier organizations before RFQ. Technical enforcement is pending independent review. | BE |

## 5. Projects, tasks, materials and supplier catalog

| ID | Rule | Enforcement |
|---|---|---|
| CAT-01 | `TaskMaterialRequirement.required_quantity > 0`. `MaterialRequestItem.requested_quantity > 0`. | DB |
| CAT-02 | Quantities cannot be compared or added unless their units and material specifications are compatible; any conversion must be an explicitly documented business rule. | BE |
| CAT-03 | `Material.material_category_id` is required and must reference an existing MaterialCategory. | DB |
| CAT-04 | A `SupplierMaterial` entry refers to one Supplier and one global Material. [S33-03](SUPPLIER_CATALOG_CONTRACT.md#1-product-owner-decision-record-s33-01--s33-07) approves one listing per Supplier/Material and a unique optional SKU per Supplier in the MVP. The PostgreSQL comparison, collation, indexes and migration require independent technical review and tests. | DB + design decision |
| CAT-05 | Supplier catalog availability does not automatically constitute a binding quotation or agreed Purchase Order price. | BE |
| CAT-06 | `MaterialCategory.name`, `Material.name`, `Material.default_unit` and non-null `Material.specification` are canonically boundary-trimmed using the exact Unicode set in the approved catalog contract. Their maximum Unicode-scalar lengths are 100, 200, 32 and 2000 respectively; blank specification becomes null. | Domain + DB |
| CAT-07 | Category names are globally unique, and Material names are unique within their Category, after PostgreSQL-authoritative case-insensitive normalized comparison. `default_unit` and `specification` are not duplicate-key members. | DB + BE |
| CAT-08 | `Material.default_unit` is case-preserving Unicode text and rejects C0/C1 control characters. It is not an enum or FK, and no unit conversion is implied. | Domain + DB + BE |
| CAT-09 | Material/Category deletion is unavailable in the MVP. All present and future catalog FKs use `ON DELETE RESTRICT`; no business-data cascade is allowed. | DB + BE |
| CAT-10 | Once a Material has any implemented business reference, its name, category, default unit and specification are immutable. A referenced category cannot be renamed. Reference detection and the update occur under the approved lock/transaction protocol and must be extended with each future Material FK. | BE + TX |
| CAT-11 | PostgreSQL `xmin` is the proposed EF optimistic-concurrency token without a business field. Future conditional updates reserve `412` for stale `If-Match`; duplicate/reference-state business conflicts use `409`. No API or concurrency endpoint is implemented by this decision record. | BE + DB + API |

## 6. Material Requests and approval lifecycle

| ID | Rule | Enforcement |
|---|---|---|
| MR-01 | Every `MaterialRequest` belongs to exactly one Project (`project_id NOT NULL`). | DB |
| MR-02 | If a Material Request references a `Task`, that Task must belong to the same Project as the Material Request. A regular FK to `Task` alone is insufficient. | BE + TX; optional composite FK |
| MR-03 | A submitted Material Request must contain at least one valid `MaterialRequestItem`; draft requests may be empty. | BE + TX |
| MR-04 | Material Request approval is performed by an authorized Project/Company Manager, not by a Supplier. | BE |
| MR-05 | **Approved policy D01:** after Manager approval, Material Request items (materials, quantities, units, specifications) are immutable. Additional/corrected demand requires a new request and Manager approval. An issued RFQ may source only currently approved, unchanged request items. | BE + TX |
| MR-06 | `MaterialRequestDecision` records who decided, the decision and the timestamp; approval history is append-only for ordinary users. | BE + OPS |
| MR-07 | Manager outcomes are **approve**, **reject**, or **request modification**. Request content is frozen during review and after approval; modification-requested content may be edited and resubmitted before final approval. Exact status enum codes are subject to the Core State Machine transition specification. | BE + TX |
| MR-08 | The request creator and decision maker must be authorized in the same Project context; default role separation follows the approved permission matrix. | BE |

## 7. RFQ ownership, consolidation and source allocations

This section is **critical** to BuildPro's agreed single-Project sourcing design.

| ID | Rule | Enforcement |
|---|---|---|
| RFQ-01 | `RFQ.project_id` is `NOT NULL` and references an existing Project. **One RFQ = one Project.** | DB |
| RFQ-02 | The Material Requests represented by an RFQ are **derived** through `RFQ -> RFQItem -> RFQItemSource -> MaterialRequestItem -> MaterialRequest`. There is **no independently persisted RFQ-to-Request header association**. Each source Request must be approved and share `RFQ.project_id`. | BE + TX; optional composite integrity design |
| RFQ-03 | Every `RFQItemSource` must trace through `MaterialRequestItem → MaterialRequest` to the **same Project** as `RFQItem → RFQ`. | BE + TX |
| RFQ-04 | `RFQItemSource.allocated_quantity > 0`; an RFQ item may aggregate quantities from several approved source request items. | DB + BE |
| RFQ-05 | At issue time, for each `RFQItem`, the sum of `RFQItemSource.allocated_quantity` equals `RFQItem.requested_quantity`, after documented compatible unit conversions if permitted. | BE + TX |
| RFQ-06 | **Approved policy D02:** Draft RFQs do not consume effective allocations. Issued RFQs consume approved allocated demand; cancellation of an unawarded RFQ releases its effective allocations transactionally but retains history. If *any* PO exists for the RFQ, direct RFQ cancellation is blocked. The sum of effective allocations cannot exceed approved eligible demand. | BE + TX |
| RFQ-07 | A consolidated RFQ item may combine only equivalent Materials and compatible specifications/units; don't merge unrelated items merely because their names look similar. | BE |
| RFQ-08 | Only `RFQItemSource` stores RFQ request provenance. Listing contributing Material Requests uses a `DISTINCT` query through source items; source changes must not create a second header association. Draft RFQs may exist with no source rows, but cannot be issued without valid source lines. | DB schema + BE |
| RFQ-09 | An issued RFQ must have at least one `RFQItem` with nonzero, approved, same-Project `RFQItemSource` records and at least one `RFQSupplier`, a valid future response deadline at issuance, and balanced allocations per RFQ item. Drafts may be empty. | BE + TX |
| RFQ-10 | An RFQ's Project cannot change after issue. Major changes to issued RFQ items/invited suppliers should follow an explicit revision/cancellation policy and preserve auditability. | BE |
| RFQ-11 | `RFQSupplier` has a unique `(rfq_id, supplier_id)` pair; it supports inviting **one or multiple** suppliers. | DB |
| RFQ-12 | Only the Procurement Officer (or an explicitly authorized equivalent business role) creates/issues RFQs and selects invited suppliers. | BE |

### Example: permitted and rejected sourcing

```text
Project A
  MR-001 APPROVED: Cement 300 bags
  MR-002 APPROVED: Cement 200 bags
       └── RFQ-010 (Project A) -> Cement 500 bags
              RFQItemSource: 300 from MR-001 + 200 from MR-002
              RFQSupplier: Supplier A and/or Supplier B

Project B
  MR-099 APPROVED: Steel 2 tons
       └── Cannot be attached to RFQ-010 (Project A)
```

**Atomic allocation example:** If `MR-001` has 300 bags approved and 200 already allocated to RFQ-005, two concurrent Procurement requests for its remaining 100 bags must not both succeed. Validate, reserve/update allocation totals, and commit under appropriate locking/isolation in **one transaction**.

### 7.1 RFQ source-of-truth and effective allocation accounting

**Structural rule (approved):** The source Request Items linked to an RFQ are **only** the items reached through `RFQItemSource`. A Draft RFQ may have no linked requests; the model does **not** persist a separate list of preselected Material Request headers. At issue time, every RFQ Item must be completely traceable to approved source items.

```text
RFQ (project_id, required)
  └── RFQItem
       └── RFQItemSource (allocated_quantity)
            └── MaterialRequestItem
                 └── MaterialRequest (project_id must equal RFQ.project_id)
```

**Approved operational policy D02:** Keep all original `RFQItemSource` rows as history after cancellation. Draft RFQs do not count as effective allocations; issued active RFQs do. An RFQ may be canceled and its effective allocation released only while there is **no PO** against that RFQ. Cancellation and re-allocation must be atomic and concurrency-safe. No automatic release is authorized from an RFQ with any PO.

A future separate PO cancellation/amendment procedure must be designed before permitting reversal of committed quantities; it is not part of controlled RFQ cancellation.

---

## 8. Supplier quotations and confidentiality

| ID | Rule | Enforcement |
|---|---|---|
| QUO-01 | A `Quotation(rfq_id, supplier_id)` must correspond to an existing `RFQSupplier` invitation. An explicit composite FK `(rfq_id, supplier_id)` can enforce the pairing. | DB + BE |
| QUO-02 | Issue #37 permits one Quotation per `(rfq_id, supplier_id)`. Only `DRAFT` allows changes. `SUBMITTED` preserves the exact terms. | DB (where supported) + BE + TX |
| QUO-03 | `QuotationItem` must reference an RFQ Item that belongs to the **same RFQ** as the parent Quotation. | BE + TX; optional composite FK |
| QUO-04 | `UNIQUE(quotation_id, rfq_item_id)` prevents duplicate quotation lines for the same RFQ item. | DB |
| QUO-05 | `QuotationItem.offered_quantity > 0`, `unit_price >= 0`, and optional `estimated_delivery_days >= 0`. Zero price can be valid; negative price is not. | DB |
| QUO-06 | Suppliers may quote **some or all** invited RFQ items; every submitted quote needs at least one valid line. | BE + TX |
| QUO-07 | Submission must satisfy the RFQ deadline and invitation status; users cannot modify submitted offers after deadline unless a deliberate amendment workflow allows it. | BE + TX |
| QUO-08 | A Supplier may read/edit only its own Quotations. Other suppliers' prices, payment terms, and selection notes are confidential. Procurement visibility and Manager read-only visibility follow the role matrix. | BE |
| QUO-09 | Store submitted commercial terms as a stable historical snapshot; changes to catalog information must not rewrite submitted quotations. | BE + TX |

## 9. Awards and Purchase Orders

| ID | Rule | Enforcement |
|---|---|---|
| PO-01 | `PurchaseOrder.rfq_id`, `quotation_id`, and `supplier_id` are required and must agree: the selected Quotation must belong to the same RFQ and Supplier. | DB FKs + BE/TX; optional composite FK |
| PO-02 | A PO belongs to exactly **one Supplier**. One RFQ may produce multiple POs, including POs to different suppliers. | DB + BE |
| PO-03 | `PurchaseOrder.po_number` is unique. The [approved PO MVP](../ai/plans/38-39-purchase-orders.md) uses globally unique server-generated numbers. | DB + design decision |
| PO-04 | Each `PurchaseOrderItem.quotation_item_id` must belong to the selected Quotation on the PO. | BE + TX; optional composite FK |
| PO-05 | `PurchaseOrderItem.ordered_quantity > 0`, `unit_price >= 0`; final price must be captured as an immutable PO-line snapshot once issued. | DB + BE |
| PO-06 | The total awarded quantity against a QuotationItem cannot exceed its offered quantity across all active/issued POs unless a documented partial/over-award exception exists. | BE + TX |
| PO-07 | A PO may be issued only from an authorized supplier selection. **No additional Manager approval is required** after valid Material Request approval. | BE |
| PO-08 | An issued PO must contain at least one PurchaseOrderItem; deletion/alteration of an issued commercial order requires a tracked cancel/amendment process. | BE + TX |
| PO-09 | Each PO inherits Project ownership through its RFQ: `PurchaseOrder → RFQ → Project`. The chosen Quotation must also belong to that RFQ. No PO may combine Projects. | BE + TX |
| PO-10 | **Approved policy D03:** `RFQ.currency_code` is mandatory (ISO 4217), selected before issue and immutable thereafter. Quotation and PO line prices inherit exactly this currency from their RFQ; cross-currency offers are rejected, and the MVP performs no automatic conversion. The approved PO MVP uses up to four price decimals and three quantity decimals with exact displayed totals. | DB + BE |

## 10. Deliveries, receiving and discrepancies

| ID | Rule | Enforcement |
|---|---|---|
| DEL-01 | Every `Delivery` references one Purchase Order; multiple Deliveries may reference the same PO. | DB |
| DEL-02 | Each `DeliveryItem.purchase_order_item_id` must belong to the **same PO** as `Delivery.purchase_order_id`. A standalone FK to a PO item does not guarantee this. | BE + TX; optional composite FK |
| DEL-03 | `DeliveryItem.shipped_quantity > 0`. Before receipt, `received_quantity`, `accepted_quantity`, `received_by_user_id`, and `received_at` may be null. | DB |
| DEL-04 | On completed receiving: `received_quantity >= 0` and `0 <= accepted_quantity <= received_quantity`; receiving user/time must be present. | DB local CHECK + BE |
| DEL-05 | Ordered, shipped, received and accepted quantities must be recorded separately. Never overwrite a PO's `ordered_quantity` based on a shipment or site receipt. | BE |
| DEL-06 | Shipped/accepted totals for a PO item must be reconciled across all its deliveries. Excess shipments, shortage, rejection or damage must be tracked and explicitly resolved; do not silently cap actual received quantity to ordered quantity. | BE + TX |
| DEL-07 | Site Engineer (or authorized project receiver) records actual quantities. Supplier may update permitted logistics/delivery statuses but cannot self-certify site acceptance. | BE |
| DEL-08 | `DeliveryDiscrepancy.affected_quantity > 0`, references a DeliveryItem, and records authorized reporter and timestamp. | DB + BE |
| DEL-09 | Damage, incorrect material, shortages, rejected quantity and quality issues must not be counted as accepted quantities unless resolved under a documented receiving workflow. | BE + TX |
| DEL-10 | Delivery status/event timestamps must be consistent with state: `dispatched_at` when dispatched; `delivered_at` when delivered. A receipt's required fields depend on its status. | BE + TX |
| DEL-11 | **Approved policy D05:** each DeliveryItem permits one confirmed receiving snapshot only. Once confirmed, received/accepted quantities, receiver and receipt timestamp are immutable; additional shipments use separate DeliveryItems. Any later correction requires a separately authorized documented process, not a silent overwrite. | BE + TX + OPS |

### Receiving arithmetic example

```text
PO-001 line: 500 cement bags ordered
Delivery 1: 200 shipped, 200 received, 190 accepted, 10 damaged
Delivery 2: 150 shipped, 150 received, 150 accepted
Accepted-to-date = 190 + 150 = 340 bags
Open acceptance quantity = 500 - 340 = 160 bags
```

**Do not confuse** `received_quantity` (physical count) with `accepted_quantity` (verified usable quantity). A discrepancy should explain the difference.

## 11. Messaging and notifications

| ID | Rule | Enforcement |
|---|---|---|
| MSG-01 | Each `Conversation` belongs to one Project under the current logical ERD. Its creator and participants must be authorized for that conversation's Project and linked business context. | DB + BE |
| MSG-02 | `ConversationParticipant(conversation_id, user_id)` prevents duplicate memberships. A Message sender must be an authorized active participant at send time. | DB + BE |
| MSG-03 | `Conversation.context_type + context_id` is a **polymorphic logical reference, not a native FK**. If set, validate that the business record exists, is consistent with `Conversation.project_id`, and may be accessed by each participant. | BE |
| MSG-04 | `Message.content` is non-null and must be meaningful after application-level validation; preserve sender/time metadata. | DB + BE |
| MSG-05 | A `Notification` is visible only to `recipient_user_id`. `Notification.is_read` is **BOOLEAN NOT NULL DEFAULT FALSE**, as defined in the corrected ERD and Data Dictionary. | DB + BE |
| MSG-06 | Notifications referencing a business record do not authorize access to that record. When the user opens it, the backend checks the underlying Project/Supplier permission again. | BE |

## 12. Candidate relational indexes and uniqueness

Indexes below are **recommendations** to carry into the physical schema after query patterns and database choice are known.

| Entity | Candidate key/index | Purpose |
|---|---|---|
| `User` | unique normalized email | Unique identity |
| `Role` | unique `code` | Role lookup |
| `Supplier` | unique `organization_id` | One supplier profile per organization |
| `MaterialCategory` | unique normalized `name` | Approved global category-name duplicate guard |
| `Material` | unique `(material_category_id, normalized name)`; index `material_category_id` | Approved category-scoped duplicate guard and FK lookup |
| `UserRole`, `ProjectMember` | composite PKs defined in ERD | Prevent duplicate assignments |
| `RFQItemSource` | composite PK `(rfq_item_id, material_request_item_id)`; index `material_request_item_id` | Sole stored source provenance; efficient request-to-RFQ traversal |
| `RFQSupplier` | PK `(rfq_id, supplier_id)` | Invitation validation |
| `Quotation` | index `(rfq_id, supplier_id, status)`; unique active pair | Supplier response lookup |
| `QuotationItem` | unique `(quotation_id, rfq_item_id)` | Unique quoted line |
| `PurchaseOrder` | unique `po_number` (scope TBD); indexes on `rfq_id`, `supplier_id` | Order lookup |
| `MaterialRequest` | index `(project_id, status)` | Project approval queue |
| `RFQ` | index `(project_id, status, submission_deadline)` | Project RFQ list |
| `Delivery` | index `(purchase_order_id, status)` | PO shipment tracking |
| `DeliveryItem` | index `(delivery_id, purchase_order_item_id)` | Receipt reconciliation |
| `Message` | index `(conversation_id, sent_at)` | Message pagination |
| `Notification` | index `(recipient_user_id, is_read, created_at)` | User inbox |

FK indexes may need separate creation depending on the selected database engine.

## 13. Approved Core State Machine enforcement (exact enum codes pending)

| Object | Precondition / transition checkpoint | Required validation |
|---|---|---|
| Material Request | Draft → Submitted | Project, requester and at least one positive-quantity item |
| Material Request | Submitted → Approved / Rejected / Modification Requested | Authorized Manager, decision history, version/approval consistency |
| RFQ | Draft → Issued | One Project, approved same-Project sources, balanced allocations, ≥1 item and ≥1 supplier, future deadline |
| Quotation | Draft → Submitted | Supplier invited, RFQ accepting quotes, on time, ≥1 valid offered line |
| Purchase Order | Draft/Prepared → Issued | Selected quotation, consistent RFQ/Supplier, valid lines/prices, procurement authorization |
| Delivery | Preparing → Dispatched | Supplier authorized, shipment lines and dispatch time consistent |
| Delivery/Receiving | Arrived → Received/Partially Received | Authorized receiver, actual quantities, accepted quantities and discrepancy capture |

**Approved policy D04:** Backend state machines, not arbitrary UI/API status writes, govern all business transitions. The table above identifies mandatory transition checkpoints; exact enum labels and a full authorized transition matrix will be finalized before backend coding. The following behaviors are settled: approved MRs are immutable; unawarded canceled RFQs release allocations; an RFQ with any PO cannot be directly canceled; a submitted supplier quotation is deadline-gated; and confirmed DeliveryItem receiving is immutable.

## 14. Transaction boundaries and error behavior

1. **Issue RFQ:** In one transaction, lock/check original approved MaterialRequestItems and current **effective** allocation totals (per a finalized cancellation policy); validate single-Project provenance, units/specifications and sums; persist `RFQItemSource`/invitations and the issuance transition atomically. Do not create any header-level source junction. On failure roll back the transition and all related writes.
2. **Submit Quotation:** Validate invitation, deadline and unique active offer; persist header and items together; prevent competing submissions creating duplicate active rows.
3. **Issue Purchase Order(s):** Check selected quotation, supplier, offered/awarded balances, and PO lines; create one or more supplier-specific POs as an atomic operation when issued together.
4. **Record Receiving:** Validate shipment and PO lineage; record received/accepted quantities, receiver metadata and associated discrepancies in one transaction. Protect cumulative accepted balances from concurrent updates.
5. **Publish Messages/Notifications:** Commit business actions first; emit notifications reliably (for example using an outbox pattern later) so an email/push failure does not undo a valid purchase order.
6. **Update Material Catalog semantics:** In one short transaction, lock affected category rows and then Material rows in sorted identifier order, check every implemented Material reference, apply uniqueness/concurrency validation, and commit or roll back atomically. Reference-creating commands take a compatible Material key-share lock so a new reference cannot race past the immutability check. Do not query placeholder tables that are not implemented.

Provide clear API error responses for invalid transitions and conflicts (`403` forbidden; `404` inaccessible/not found per security policy; `409` conflict; `422` validation failure, subject to final API conventions). Do not expose other suppliers' confidential record existence through error messages.

## 15. Security, audit and data retention

- Enforce authenticated user, effective Roles, Project membership, Organization boundary and business-object ownership **for every request**.
- Keep secret credentials out of repository files; store secure salted password hashes, never plaintext passwords.
- Record actionable audit metadata for approvals, RFQ issue/amendment, supplier selection, PO issue/cancellation and site receiving. The current 30-entity ERD **does not include a general `AuditLog` entity**; decide whether existing history tables are sufficient.
- Protect supplier quotations, attachments and messages from unauthorized API and file-storage access.
- Apply backups and tested restore procedures to the chosen database; operational objectives and retention schedules remain to be defined.
- Do not silently delete records that support procurement or financial accountability; define archive/anonymization policies separately.

## 16. Traceability and negative-test checklist

These are acceptance **tests to implement later**, not claims that the database or backend has already passed.

| Test ID | Scenario | Expected outcome |
|---|---|---|
| T-01 | User gets two different Roles | Both stored; no duplicate UserRole pair |
| T-02 | Same user added twice to same Project | Duplicate membership rejected |
| T-03 | MR references a Task in another Project | Rejected |
| T-04 | MR with no items submitted | Rejected; may remain Draft |
| T-05 | Supplier attempts to approve an MR | Forbidden |
| T-06 | RFQ for Project A links approved MR from Project B | Rejected |
| T-07 | RFQ for Project A combines two approved MRs from Project A | Allowed |
| T-08 | RFQ sources an unapproved or modified-after-approval MR item | Rejected |
| T-09 | Parallel RFQs over-allocate the same MR Item | At most the eligible quantity commits |
| T-10 | RFQ Item source allocation sum differs from RFQ line quantity at issue | Rejected |
| T-11 | RFQ issued with zero invited suppliers | Rejected |
| T-12 | Supplier not invited attempts to submit a quotation | Forbidden/rejected |
| T-13 | Supplier attempts to read a competitor's quotation | Forbidden/not disclosed |
| T-14 | Quotation Item belongs to a different RFQ than quotation header | Rejected |
| T-15 | PO references selected quotation but different supplier | Rejected |
| T-16 | One RFQ awards two suppliers with separate POs | Allowed |
| T-17 | Multiple POs cumulatively exceed the same quoted available quantity | Rejected unless explicit exception |
| T-18 | Delivery Item references a PO Item from another PO | Rejected |
| T-19 | Delivery accepted quantity exceeds actual received quantity | Rejected |
| T-20 | PO delivered in multiple shipments with discrepancies | Accepted quantities correctly reconciled |
| T-21 | Nonparticipant attempts to send/read messages in conversation | Forbidden |
| T-22 | Notification recipient attempts to access unrelated Project via linked notification | Forbidden |
| T-23 | RFQ item references valid source items from multiple approved Material Requests in one Project | Allowed; contributing MR list is obtained from `RFQItemSource` joins |
| T-24 | RFQ source joins attempt to include Project B request in Project A RFQ | Rejected even if the item is approved |
| T-25 | Draft RFQ has no source allocations, then user attempts to issue it | Draft allowed; issue rejected |
| T-26 | Inspection of schema confirms `RFQMaterialRequest` is absent | Pass only when no such table/entity exists |
| T-27 | New Notification inserted without explicit `is_read` value | Defaults to FALSE and never NULL |
| T-28 | Supplier user accesses Project-wide conversation merely because of an RFQ invitation | Forbidden unless conversation-context permission is explicitly granted |
| T-29 | Attempt forbidden status transition (e.g., edit approved MR or cancel RFQ after PO issuance) | Rejected by backend Core State Machine |
| T-30 | Concurrent reallocation after cancellation of RFQ without PO | Released allocations can be reused once only, transactionally; no double-allocation |

## 17. Resolved decisions and open design blockers before physical schema

### 17.1 Decisions confirmed in this Step 3 revision

| Item | Finalized design statement |
|---|---|
| Source provenance | **`RFQItemSource` only**; no stored header RFQ-to-MaterialRequest table. |
| RFQ Project | Every RFQ belongs to **exactly one Project**; every source Material Request must belong to the same Project. |
| Supplier scope | One RFQ may invite one or several Suppliers; no cross-supplier quotation visibility. |
| Supplier award | Procurement Officer selects Suppliers without an additional Manager approval after the request approval. |
| Purchase Orders | Multiple POs per RFQ; each PO is assigned to exactly one Supplier. |
| Receiving | Multiple Deliveries per PO; quantities ordered, shipped, received and accepted are distinct. |
| Notification read status | `is_read` is non-nullable with default `FALSE`. |

### 17.2 Six decisions now approved in Step 3.7

| Decision | Approved choice | Enforcement |
|---|---|---|
| D01 — MR Revision | Immutable After Approval | Backend locks approved request items; new MR for additional quantities. |
| D02 — RFQ Cancellation | Controlled Cancellation | Draft/unawarded canceled RFQs release effective allocations transactionally; block if any PO exists. |
| D03 — Currency | One Currency per RFQ | Required ISO 4217 `RFQ.currency_code`, locked on issue; quotations/POs inherit; no conversion. |
| D04 — Status | Core State Machines | Backend enforces transition and actor checks; full enum vocabulary is an implementation task. |
| D05 — Receiving | Single Confirmed Receiving per DeliveryItem | One immutable confirmed receipt; separate DeliveryItem for later shipments. |
| D06 — Supplier Access | Strict Resource-Based Supplier Access | Scope RFQ/quotation/PO/delivery/message reads and writes to invited/owned/participating resources. |

### 17.3 Additional implementation choices not yet specified

These do **not** invalidate the six approved policy directions, but should be resolved before physical schema or API rollout:

- Monetary DECIMAL precision and rounding mode; ISO currency code validation mechanism.
- Concrete enum/status labels, allowed actor-specific transitions, and quotation resubmission semantics.
- Separate process for issued PO cancellation/amendment and immutable receipt correction.
- Whether a supplier can list multiple SKU variants for one material and PO-number uniqueness scope.
- Exact audit-log mechanism and storage for attachments; supplier message-context permission resolution.


## 18. Step 3.7 Fix 05 acceptance criteria

- [x] Rules reference the 30-entity logical design without relying on a stored header RFQ/request junction.
- [x] Single-Project RFQ ownership and same-Project source validation are explicitly specified.
- [x] Multi-request consolidation, source allocation, multi-supplier quotation, multi-PO awards and partial receiving have defined checks.
- [x] DB constraints are distinguished from backend authorization/transactional validation.
- [x] Negative scenarios and implementation-specific open questions are documented.
- [x] Team approved the six Step 3.7 business-policy choices; additional implementation details remain to be finalized.
- [x] Corrections to `DOMAIN_MODEL.md`, `ENTITY_RELATIONSHIPS.md`, `ERD.puml`, and `DATA_DICTIONARY.md` are available in the prepared Step 3.7 files; verify the actual GitHub working tree before merge.
- [ ] Step 3.7 final validation is completed before the Step 3 PR to `main`.

## 19. Traceability against latest artifacts and audit findings

| Finding | Status after six decisions | Follow-up |
|---|---|---|
| F-01/F-10 source junction and domain | **Resolved in documents** | 30 entities; verify branch diff |
| F-02 approved-request revision | **Approved D01** | Enforce immutable approved MR lines |
| F-03 cancellation and effective allocation | **Approved D02** | Enforce transactional release only if zero POs |
| F-04 currency | **Approved D03** | RFQ.currency_code included; choose precision/rounding |
| F-05 core state machines | **Approved D04** | Finalize exact status labels and transition permissions before coding |
| F-06 context ID key | **Corrected** | Logical reference, backend authorization |
| F-07 notification default | **Corrected** | NOT NULL DEFAULT FALSE |
| F-08 receiving events | **Approved D05** | One confirmed receipt; no overwrite |
| F-09 supplier isolation | **Approved D06** | Record-level permission tests |
| F-11 ERD overview cardinality | **Corrected** | Draft vs issued behavior distinguished |
| F-12 dictionary descriptions | **Improved** | Final editorial spot-check |

---

## 20. Decision acceptance tests to implement

| Test ID | Scenario | Expected result |
|---|---|---|
| D-01 | Edit quantity on Approved MaterialRequestItem | Rejected; create new MR instead |
| D-02a | Cancel Issued RFQ with no PurchaseOrder | Cancellation committed; historical source rows retained, effective quantities released |
| D-02b | Cancel RFQ that has any PurchaseOrder | Rejected; direct cancellation forbidden |
| D-03 | Supplier attempts Quotation price in a currency other than RFQ.currency_code | Rejected; no automatic FX conversion |
| D-04 | Unauthorized caller forces a status change directly | Rejected regardless of client UI |
| D-05 | Confirm receiving twice on same DeliveryItem | Second confirmation rejected, historical receipt unchanged |
| D-06a | Supplier A requests Supplier B's quotation | Forbidden or not-found without information leakage |
| D-06b | Invited Supplier requests general Project details | Forbidden unless separately and explicitly authorized |
