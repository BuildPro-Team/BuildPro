# BuildPro — Database Rules and Constraints

**Step:** 3.6 — Domain Modeling & Database Analysis  
**Document status:** Review draft v0.1 — pending Step 3.7 Final Validation  
**Applies to:** `DOMAIN_MODEL.md`, `ENTITY_RELATIONSHIPS.md`, `ERD.puml`, `DATA_DICTIONARY.md`  
**Scope:** The 31 entities in the current logical ERD. This is a **database-independent specification**, not an executable SQL migration.

## 1. Purpose and governing decisions

This document translates the approved BuildPro domain rules into enforceable integrity requirements. It separates **declarative database constraints** from **transactional business validation** and **authorization checks**. An application form or mobile interface must never be the only enforcement layer.

The approved sourcing model is:

1. **Each RFQ belongs to exactly one Project.** `RFQ.project_id` is mandatory.
2. One RFQ can consolidate **multiple approved Material Requests from that same Project**; cross-project aggregation is prohibited.
3. One approved Material Request can contribute to multiple RFQs; each material line's allocated quantities remain traceable through `RFQItemSource`.
4. One RFQ can invite **one or more Suppliers**; competing supplier offers are confidential.
5. The Procurement Officer selects supplier(s), **without a second manager approval**. The Project/Company Manager first approves the underlying Material Requests.
6. One RFQ can generate **multiple Purchase Orders**. Each PO concerns **one Supplier** and inherits the Project from its RFQ.
7. One PO can be fulfilled through **multiple deliveries**. Ordered, shipped, physically received, and accepted quantities have different meanings.

These are business invariants, independent of the eventual choice of database engine or backend technology.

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
| GEN-04 | Composite junction PKs prevent duplicate links: `UserRole(user_id, role_id)`, `ProjectMember(project_id, user_id)`, `RFQMaterialRequest(rfq_id, material_request_id)`, `RFQItemSource(rfq_item_id, material_request_item_id)`, `RFQSupplier(rfq_id, supplier_id)`, and `ConversationParticipant(conversation_id, user_id)`. | DB |
| GEN-05 | Money and quantities use fixed-precision decimals, never binary float. Decimal precision and unit normalization remain to be chosen before SQL migrations. | DB + BE |
| GEN-06 | Source-document identity, author, and event timestamps are preserved for audit. Use UTC timestamps; do not fabricate historical timestamps. | BE + OPS |
| GEN-07 | Prevent deletion of business records referenced by approval decisions, RFQs, quotations, POs, deliveries or discrepancies. Prefer status-based deactivation and explicit retention rules; avoid cascading business-data deletion. | DB + BE + OPS |
| GEN-08 | `status`, `decision`, `priority`, `invitation_status`, and other logical `enum` fields must use documented allowed values before migrations; validate every requested change. | DB + BE |
| GEN-09 | For issued or submitted documents, require valid child lines; drafts may legitimately contain zero lines. Child-existence requirements are checked at transition time. | BE + TX |
| GEN-10 | Changes to records that other finalized documents depend on must preserve historical meaning; prefer immutable snapshots or explicit revisions over silently modifying ordered quantities/prices. | BE + TX |

## 4. Organization, accounts, roles and project membership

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
| ID-09 | RBAC is enforced on every backend endpoint and record read/write, not just by hiding web/mobile controls. Supplier account access is restricted to permitted invitations, quotes, POs, and deliveries. | BE |
| ID-10 | Cross-organization access is denied except for an explicit, narrowly scoped supplier-to-buyer collaboration link (such as an RFQ invitation). | BE |

## 5. Projects, tasks, materials and supplier catalog

| ID | Rule | Enforcement |
|---|---|---|
| CAT-01 | `TaskMaterialRequirement.required_quantity > 0`. `MaterialRequestItem.requested_quantity > 0`. | DB |
| CAT-02 | Quantities cannot be compared or added unless their units and material specifications are compatible; any conversion must be an explicitly documented business rule. | BE |
| CAT-03 | `Material.material_category_id` is required and must reference an existing MaterialCategory. | DB |
| CAT-04 | A `SupplierMaterial` entry must refer to its supplier and catalog material. Whether one Supplier may list the same Material under multiple SKUs is **not yet decided**; do not enforce `UNIQUE(supplier_id, material_id)` until that decision is made. | DB + design decision |
| CAT-05 | Supplier catalog availability does not automatically constitute a binding quotation or agreed Purchase Order price. | BE |

## 6. Material Requests and approval lifecycle

| ID | Rule | Enforcement |
|---|---|---|
| MR-01 | Every `MaterialRequest` belongs to exactly one Project (`project_id NOT NULL`). | DB |
| MR-02 | If a Material Request references a `Task`, that Task must belong to the same Project as the Material Request. A regular FK to `Task` alone is insufficient. | BE + TX; optional composite FK |
| MR-03 | A submitted Material Request must contain at least one valid `MaterialRequestItem`; draft requests may be empty. | BE + TX |
| MR-04 | Material Request approval is performed by an authorized Project/Company Manager, not by a Supplier. | BE |
| MR-05 | Only an **approved, currently valid** Material Request can contribute source material to an RFQ. A prior approval cannot implicitly approve materially changed quantities/specifications. | BE + TX |
| MR-06 | `MaterialRequestDecision` records who decided, the decision and the timestamp; approval history is append-only for ordinary users. | BE + OPS |
| MR-07 | Valid decisions include **APPROVED**, **REJECTED**, and **MODIFICATION_REQUESTED** as proposed vocabulary; approval workflow transitions and resubmission/version policy must be fixed before coding. | BE + design decision |
| MR-08 | The request creator and decision maker must be authorized in the same Project context; default role separation follows the approved permission matrix. | BE |

## 7. RFQ ownership, consolidation and source allocations

This section is **critical** to BuildPro's agreed single-Project sourcing design.

| ID | Rule | Enforcement |
|---|---|---|
| RFQ-01 | `RFQ.project_id` is `NOT NULL` and references an existing Project. **One RFQ = one Project.** | DB |
| RFQ-02 | For every `RFQMaterialRequest(rfq_id, material_request_id)`, the source Material Request must be approved and `MaterialRequest.project_id == RFQ.project_id`. | BE + TX; optional composite FK for project equality |
| RFQ-03 | Every `RFQItemSource` must trace through `MaterialRequestItem → MaterialRequest` to the **same Project** as `RFQItem → RFQ`. | BE + TX |
| RFQ-04 | `RFQItemSource.allocated_quantity > 0`; an RFQ item may aggregate quantities from several approved source request items. | DB + BE |
| RFQ-05 | At issue time, for each `RFQItem`, the sum of `RFQItemSource.allocated_quantity` equals `RFQItem.requested_quantity`, after documented compatible unit conversions if permitted. | BE + TX |
| RFQ-06 | A source request item can be allocated across several RFQs, but the sum of its **active allocations** cannot exceed its approved eligible quantity. Define allocation release behavior for canceled RFQs; do not double-source. | BE + TX |
| RFQ-07 | A consolidated RFQ item may combine only equivalent Materials and compatible specifications/units; don't merge unrelated items merely because their names look similar. | BE |
| RFQ-08 | If both `RFQMaterialRequest` and `RFQItemSource` are stored, each header-level RFQ/request link must agree with the actual item sources. Resolve whether to **keep both** or derive header links from item sources before final schema. | BE + TX + design decision |
| RFQ-09 | A published/issued RFQ must have at least one `RFQItem` and one `RFQSupplier`, a valid future response deadline at publication, and Project-consistent approved sources. | BE + TX |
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

## 8. Supplier quotations and confidentiality

| ID | Rule | Enforcement |
|---|---|---|
| QUO-01 | A `Quotation(rfq_id, supplier_id)` must correspond to an existing `RFQSupplier` invitation. An explicit composite FK `(rfq_id, supplier_id)` can enforce the pairing. | DB + BE |
| QUO-02 | Permit at most **one active Quotation** per `(rfq_id, supplier_id)`; the definition of *active* and handling of revisions/drafts must be finalized. | DB (where supported) + BE + TX |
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
| PO-03 | `PurchaseOrder.po_number` is unique. Define whether numbers are globally unique or scoped to an Organization before implementation. | DB + design decision |
| PO-04 | Each `PurchaseOrderItem.quotation_item_id` must belong to the selected Quotation on the PO. | BE + TX; optional composite FK |
| PO-05 | `PurchaseOrderItem.ordered_quantity > 0`, `unit_price >= 0`; final price must be captured as an immutable PO-line snapshot once issued. | DB + BE |
| PO-06 | The total awarded quantity against a QuotationItem cannot exceed its offered quantity across all active/issued POs unless a documented partial/over-award exception exists. | BE + TX |
| PO-07 | A PO may be issued only from an authorized supplier selection. **No additional Manager approval is required** after valid Material Request approval. | BE |
| PO-08 | An issued PO must contain at least one PurchaseOrderItem; deletion/alteration of an issued commercial order requires a tracked cancel/amendment process. | BE + TX |
| PO-09 | Each PO inherits Project ownership through its RFQ: `PurchaseOrder → RFQ → Project`. The chosen Quotation must also belong to that RFQ. No PO may combine Projects. | BE + TX |
| PO-10 | Settle transaction currency and monetary rounding before producing a physical database schema; the current ERD stores `unit_price` without `currency_code`. | Design decision |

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
| DEL-11 | Historical discrepancy reports and receiving events must remain auditable; attachment URLs require secure authorization and retention rules. | BE + OPS |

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
| MSG-03 | `Conversation.context_type + context_id` is a **polymorphic logical reference**, **not a native FK**. If set, validate that the business record exists and belongs to `Conversation.project_id`. | BE + design decision |
| MSG-04 | `Message.content` is non-null and must be meaningful after application-level validation; preserve sender/time metadata. | DB + BE |
| MSG-05 | A `Notification` is visible only to `recipient_user_id`; default `is_read = false` is recommended (the draft dictionary currently marks this field nullable). | DB + BE |
| MSG-06 | Notifications referencing a business record do not authorize access to that record. When the user opens it, the backend checks the underlying Project/Supplier permission again. | BE |

## 12. Candidate relational indexes and uniqueness

Indexes below are **recommendations** to carry into the physical schema after query patterns and database choice are known.

| Entity | Candidate key/index | Purpose |
|---|---|---|
| `User` | unique normalized email | Unique identity |
| `Role` | unique `code` | Role lookup |
| `Supplier` | unique `organization_id` | One supplier profile per organization |
| `UserRole`, `ProjectMember` | composite PKs defined in ERD | Prevent duplicate assignments |
| `RFQMaterialRequest` | PK `(rfq_id, material_request_id)`; index `material_request_id` | Request-to-RFQ navigation |
| `RFQItemSource` | PK `(rfq_item_id, material_request_item_id)`; index `material_request_item_id` | Allocation and sum checks |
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

## 13. Proposed state validation (not final status vocabulary)

| Object | Precondition / transition checkpoint | Required validation |
|---|---|---|
| Material Request | Draft → Submitted | Project, requester and at least one positive-quantity item |
| Material Request | Submitted → Approved / Rejected / Modification Requested | Authorized Manager, decision history, version/approval consistency |
| RFQ | Draft → Issued | One Project, approved same-Project sources, balanced allocations, ≥1 item and ≥1 supplier, future deadline |
| Quotation | Draft → Submitted | Supplier invited, RFQ accepting quotes, on time, ≥1 valid offered line |
| Purchase Order | Draft/Prepared → Issued | Selected quotation, consistent RFQ/Supplier, valid lines/prices, procurement authorization |
| Delivery | Preparing → Dispatched | Supplier authorized, shipment lines and dispatch time consistent |
| Delivery/Receiving | Arrived → Received/Partially Received | Authorized receiver, actual quantities, accepted quantities and discrepancy capture |

**Do not hard-code this table as the final enum list.** Exact statuses, cancellations, returns, amendments, deadlines and resubmission behavior need an approved state-transition specification in Step 3.7 or before implementation.

## 14. Transaction boundaries and error behavior

1. **Issue RFQ:** Lock/check source Request Items and current allocation totals; validate Project and approval; write item sources and invitations; change RFQ state; commit atomically. On failure, roll back all changes.
2. **Submit Quotation:** Validate invitation, deadline and unique active offer; persist header and items together; prevent competing submissions creating duplicate active rows.
3. **Issue Purchase Order(s):** Check selected quotation, supplier, offered/awarded balances, and PO lines; create one or more supplier-specific POs as an atomic operation when issued together.
4. **Record Receiving:** Validate shipment and PO lineage; record received/accepted quantities, receiver metadata and associated discrepancies in one transaction. Protect cumulative accepted balances from concurrent updates.
5. **Publish Messages/Notifications:** Commit business actions first; emit notifications reliably (for example using an outbox pattern later) so an email/push failure does not undo a valid purchase order.

Provide clear API error responses for invalid transitions and conflicts (`403` forbidden; `404` inaccessible/not found per security policy; `409` conflict; `422` validation failure, subject to final API conventions). Do not expose other suppliers' confidential record existence through error messages.

## 15. Security, audit and data retention

- Enforce authenticated user, effective Roles, Project membership, Organization boundary and business-object ownership **for every request**.
- Keep secret credentials out of repository files; store secure salted password hashes, never plaintext passwords.
- Record actionable audit metadata for approvals, RFQ issue/amendment, supplier selection, PO issue/cancellation and site receiving. The current 31-entity ERD **does not yet include a general `AuditLog` entity**; decide whether existing history tables are sufficient.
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

## 17. Open design decisions / blockers before physical schema

| Priority | Item | Decision needed |
|---|---|---|
| **High** | `RFQMaterialRequest` redundancy | Keep both header junction and `RFQItemSource` (synchronize transactionally), or derive header links from item sources and remove the stored junction. Keep 31 entities **provisionally** until decided. |
| **High** | Approval snapshot/version | Specify how edited/resubmitted Material Requests invalidate old approvals and previously sourced quantities. |
| **High** | Cancellation and allocation release | Define how canceled RFQs/POs affect remaining source and awarded balances, including historical audit records. |
| **High** | Currency and precision | Add a currency policy / `currency_code` where required, decide decimal scales and monetary rounding. |
| **High** | Issued document mutation | Formalize which changes require revisions vs a cancellation/new document. |
| **Medium** | Quotation revision & active definition | Choose status codes, unique-active-index approach and revision policy. |
| **Medium** | Supplier catalog identity | Allow multiple SKUs per Supplier/Material, or enforce one catalog record per pair. |
| **Medium** | Receiving history | Confirm whether `DeliveryItem` is sufficient or a separate Receiving event/history entity is needed. |
| **Medium** | Message context references | Retain polymorphic `context_type/context_id` with BE checks or use typed relational references. |
| **Medium** | Supplier and Organization permissions | Define how supplier Users relate to Supplier profile; enforce tenant boundary without blocking invited supplier participation. |
| **Medium** | Exact status and enum vocabularies | Fix approved states and transitions for each workflow module. |
| **Low** | Naming corrections in Data Dictionary | `Conversation.context_id` is a logical reference, **not** an FK despite its current dictionary key column; correct this during Step 3.7. |

## 18. Step 3.6 acceptance criteria

- [x] Rules cover all 31 logical ERD entities and their relevant cross-entity invariants.
- [x] Single-Project RFQ ownership and same-Project source validation are explicitly specified.
- [x] Multi-request consolidation, source allocation, multi-supplier quotation, multi-PO awards and partial receiving have defined checks.
- [x] DB constraints are distinguished from backend authorization/transactional validation.
- [x] Negative scenarios and high-impact unresolved schema decisions are documented.
- [ ] Team reviews the document and approves outstanding design decisions.
- [ ] `DOMAIN_MODEL.md`, `ENTITY_RELATIONSHIPS.md`, `ERD.puml`, and `DATA_DICTIONARY.md` are synchronized to those decisions.
- [ ] Step 3.7 final validation is completed before the Step 3 PR to `main`.

**Next:** Step 3.7 — Final Domain/ERD/Data Dictionary Consistency Review and decision closure. Then open one PR from `docs/domain-modeling` to `main`.
