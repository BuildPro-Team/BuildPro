# BuildPro Role-Permission Matrix

This document defines the main permissions assigned to each user role in BuildPro.

BuildPro uses role-based access control (RBAC), where each role is granted access only to the functions required for its responsibilities.

## SEC-08 Decision Record — Material Catalog

**Status: APPROVED on 2026-10-25.** The project owner confirmed that Ahmad and Alaa agreed to **Option A — Global Shared Material Catalog** for GitHub Issue #12. Alaa's agreement was communicated privately outside GitHub and is not represented as a GitHub review. This records the policy decision only; it does not claim implementation or test completion.

- `MaterialCategory` and `Material` are one global shared catalog with no `organization_id`, new business entity or ERD change.
- Authenticated Managers, Site Engineers, Procurement Officers and Suppliers may read the catalog. Managers, Site Engineers and Suppliers are read-only in the MVP.
- Procurement Officers alone may create/update shared categories and materials, with strict backend authorization and validation. System Administrator status does not automatically grant catalog management authority.
- Materials already referenced by business operations must retain their name, category, default unit and specification; referenced category classification is protected. Material and category deletion is outside the MVP.
- `SupplierMaterial` management belongs to a separate feature. Duplicate keys, validation limits, Unicode normalization and safe-update/conflict rules are approved in the [Material Catalog Database Contract](design/MATERIAL_CATALOG_DATABASE_CONTRACT.md). Domain, EF/PostgreSQL persistence, the eight authorized GET/POST/PATCH APIs, and React/Android-first Flutter catalog experiences are implemented. The fail-closed reference guard covers every currently implemented Material FK; future Material-reference features must extend that coverage and its tests. DELETE remains unimplemented. Current delivery evidence is recorded in the [Material Catalog report](implementation/MATERIAL_CATALOG_DELIVERY.md).

## Project Management decision — APPROVED 2026-10-27

[Issue #22 approval](https://github.com/BuildPro-Team/BuildPro/issues/22#issuecomment-6449753366) and the [Project contract](design/PROJECT_MANAGEMENT_CONTRACT.md) resolve Project SEC-12 scope: active construction-organization Managers manage all own-org Projects; E/P need current membership to read; rosters/selectors and member writes are Manager-only. A removed Manager membership does not remove role-derived organization-wide authority. Supplier invitations and Administrator-only status never grant Project access. Domain/persistence and the nine Project APIs with current-state resource-read/write policies are implemented; [backend evidence](implementation/PROJECT_MANAGEMENT_BACKEND.md). Backend, React and Android-first Flutter Project Management are implemented. [React](implementation/PROJECT_MANAGEMENT_REACT.md) and [Flutter](implementation/PROJECT_MANAGEMENT_FLUTTER.md) evidence are recorded separately. Task policy is recorded separately below.

## Task Management product decision — OWNER APPROVED 2026-11-15; TECHNICAL REVIEW PENDING

The product choices and operation rules for [Issue #23](https://github.com/BuildPro-Team/BuildPro/issues/23) are in the [Task Management contract](design/TASK_MANAGEMENT_CONTRACT.md). The requester amended TM-18 to authorize the isolated Draft implementation. Independent technical, security and database review, outstanding governance and required CI remain acceptance gates. [Draft implementation and verification](implementation/TASK_MANAGEMENT_MVP.md)

| Task operation | Manager | Assigned Site Engineer | Other member Site Engineer | Member Procurement Officer | Supplier / Administrator-only |
|---|---:|---:|---:|---:|---:|
| Read scoped Tasks and requirements | ✅ | ✅ | ✅ | ✅ | ❌ |
| Create Task; change title/due date/assignee | ✅ | ❌ | ❌ | ❌ | ❌ |
| Start/complete Task | ✅, assignee preconditions apply | ✅, own Task | ❌ | ❌ | ❌ |
| Create a material requirement | ✅ | ✅, own mutable Task | ❌ | ❌ | ❌ |
| Update requirement quantity | ✅ | ✅, own mutable Task | ❌ | ❌ | ❌ |
| Change requirement Material or delete requirement | ❌ | ❌ | ❌ | ❌ | ❌ |

Managers operate only in authorized Projects of their active construction organization. Engineer and Procurement reads require current Project membership. Assignment requires an active current-member `SITE_ENGINEER`. UI visibility never replaces server enforcement.

## Permission Legend

| Symbol | Meaning |
|---|---|
| ✅ | Full access / allowed action |
| 👁️ | View-only access |
| ❌ | No access |
| Limited | Limited access based on assigned project or responsibility |
| Own Only | Access only to records related to the current supplier |

---

## Business Roles

The main business roles in BuildPro are:

- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier

## Role-Permission Matrix

| Function | Project / Company Manager | Site Engineer | Procurement Officer | Supplier |
|---|:---:|:---:|:---:|:---:|
| View Assigned Projects | ✅ | ✅ | ✅ | ❌ |
| Create / Manage Projects | ✅ | ❌ | ❌ | ❌ |
| View Shared Material Catalog | 👁️ | 👁️ | 👁️ | 👁️ |
| Create / Update Shared Material Catalog | ❌ | ❌ | ✅ | ❌ |
| Manage own Supplier Profile and Listings | ❌ | ❌ | ❌ | Own Only |
| Discover Supplier Catalog before RFQ (S33-05) | ❌ | ❌ | 👁️ | ❌ |
| Create Material Request | ❌ | ✅ | ❌ | ❌ |
| Edit Draft Material Request | ❌ | ✅ | ❌ | ❌ |
| View Material Request | ✅ | ✅ | ✅ | ❌ |
| Approve / Reject Material Request | ✅ | ❌ | ❌ | ❌ |
| Request Material Request Modification | ✅ | ❌ | ❌ | ❌ |
| View Material Request Decision History | ✅ | Limited | ❌ | ❌ |
| Create RFQ | ❌ | ❌ | ✅ | ❌ |
| Select Suppliers for RFQ | ❌ | ❌ | ✅ | ❌ |
| Issue RFQ | ❌ | ❌ | ✅ | ❌ |
| Cancel RFQ | ❌ | ❌ | ✅ | ❌ |
| View RFQ | 👁️ | ❌ | ✅ | Own Only |
| Submit Quotation | ❌ | ❌ | ❌ | ✅ |
| Edit Draft Quotation Before Deadline | ❌ | ❌ | ❌ | ✅ |
| View Submitted Quotations | 👁️ | ❌ | ✅ | Own Only |
| Compare Quotations | 👁️ | ❌ | ✅ | ❌ |
| Select Supplier | ❌ | ❌ | ✅ | ❌ |
| Create Purchase Order | ❌ | ❌ | ✅ | ❌ |
| View Purchase Order | ✅ | 👁️ | ✅ | Own Only |
| Update Delivery Status | ❌ | ❌ | 👁️ | ✅ |
| View Delivery Status | ✅ | ✅ | ✅ | Own Only |
| Receive Materials | ❌ | ✅ | 👁️ | ❌ |
| Record Partial Delivery | ❌ | ✅ | 👁️ | ❌ |
| Report Delivery Discrepancy | ❌ | ✅ | 👁️ | ❌ |
| View Delivery Issues | ✅ | ✅ | ✅ | Own Only |
| View Dashboard | ✅ | ✅ | ✅ | ✅ |
| View Reports | ✅ | Limited | ✅ | Limited |
| Start a context conversation | ✅ | ✅ | ✅ | ❌ |
| Read and send in own eligible conversations | ✅ | ✅ | ✅ | Own Only |
| View Notifications | ✅ | ✅ | ✅ | ✅ |

[Messaging scope](implementation/MESSAGING_MVP.md) requires explicit participation and current context permission for all actors. Site Engineers can use assigned Project and Delivery conversations. Supplier participants use the linked invited RFQ or owned PO or Delivery.

The [Delivery and Receiving MVP](implementation/DELIVERY_RECEIVING_MVP.md) limits supplier shipment commands to owned issued orders. Assigned Site Engineers confirm receipt. Assigned Procurement Officers and owning-organization Managers monitor. Supplier projections include discrepancy types and quantities. Buyer views include receiver identity and discrepancy descriptions.

For the [comparison and PO MVP](implementation/PURCHASE_ORDER_MVP.md), Managers in the owning buyer organization have read-only access. Procurement Officers must be current Project members and may select and issue while the Project is active. Active Supplier users see issued orders belonging to their own organization. Site Engineer PO read access is outside this release.

The Supplier Catalog rows record the [product-approved and branch-implemented Issue #33 scope](design/SUPPLIER_CATALOG_CONTRACT.md). An active user with a valid session and the current Supplier role in the owning active Supplier Organization can read the own profile and retained listings. Listing writes require an active profile. Discovery requires current Procurement Officer authority in an active Construction Company and exposes only the buyer projection of active Suppliers in active Supplier Organizations. A Supplier + Procurement Officer account gets owner access in a Supplier Organization or buyer access in a Construction Company, not both. Manager-only, Site Engineer-only and Administrator-only accounts get neither. Existing SEC-08 Procurement Officer authority over the separate global Material Catalog is unchanged. See [F55-01 and pending review](implementation/SUPPLIER_CATALOG_DELIVERY.md#backend-findings-and-verification).

The Material Request rows follow [MR-D02](design/MATERIAL_REQUEST_CONTRACT.md). Create, edit, item changes and submit require a current `SITE_ENGINEER` who is a current member of the active Project **and** the request's originator. Editing is allowed only in `DRAFT` or `MODIFICATION_REQUESTED`. Viewing is organization-wide for an active Manager and membership-scoped for Site Engineers and Procurement Officers. Out-of-scope requests are concealed as 404. Manager takes precedence over Site Engineer for requester writes. Only a different Manager in the owning active organization may decide a pending request on an ACTIVE Project. History is available to owning-organization Managers and eligible Site Engineer originators with current Project membership. See the [confirmed #35 policies](design/MATERIAL_REQUEST_APPROVAL_CONTRACT.md#confirmed-integration-policies). Independent technical review is pending.

The [RFQ MVP contract](implementation/RFQ_MVP.md) requires Procurement Officer role, owning active buyer organization and current Project membership for RFQ writes. Active Projects allow draft changes and issue. Eligible cancellation is available in Active and Completed Projects. Managers have organization-wide read access. Supplier visibility requires an active profile and an active invitation to the issued RFQ.

The [Supplier Quotation contract](design/SUPPLIER_QUOTATION_CONTRACT.md) grants a Supplier current-invitation access to its own quotation and draft changes before the deadline. Current Procurement Officer Project members and Managers in the owning active buyer organization can read submitted offers immediately, including retained history after cancellation.

---

## Role Responsibilities

### Project / Company Manager

The Project / Company Manager is responsible for supervising projects and approving material requests.

Main responsibilities include:

- Managing construction projects.
- Reviewing Material Requests.
- Approving or rejecting Material Requests.
- Requesting modifications to Material Requests.
- Viewing the shared Material Catalog as read-only reference data.
- Monitoring RFQs, quotations, Purchase Orders, and deliveries.
- Viewing dashboards and reports.
- Monitoring procurement performance.

The Manager can view procurement activities and the shared Material Catalog, but cannot manage that catalog in the MVP and does not directly create RFQs, submit quotations, or receive materials.

---

### Site Engineer

The Site Engineer is responsible for identifying material requirements at the construction site and verifying delivered materials.

Main responsibilities include:

- Creating Material Requests.
- Editing Material Requests while they are still in draft status.
- Monitoring Material Request status.
- Viewing relevant project information and the shared Material Catalog as read-only reference data.
- Receiving delivered materials.
- Recording actual received quantities.
- Recording partial deliveries.
- Reporting shortages, damages, incorrect materials, or rejected materials.
- Attaching supporting notes, images, or documents when required.

The Site Engineer does not approve Material Requests or manage supplier quotations.

---

### Procurement Officer

The Procurement Officer is responsible for managing the procurement process after a Material Request has been approved.

Main responsibilities include:

- Reviewing approved Material Requests.
- Creating RFQs.
- Selecting suppliers for RFQs.
- Sending RFQs to suppliers.
- Reviewing submitted quotations.
- Comparing supplier quotations.
- Selecting suppliers.
- Creating Purchase Orders.
- Monitoring supplier delivery progress.
- Creating and updating shared `MaterialCategory` and `Material` records under backend authorization and validation.
- Managing supplier information only where a separate approved feature permits it.
- Viewing procurement reports and dashboards.

The Procurement Officer has final authority to select suppliers and does not require additional Manager approval for supplier selection.

---

### Supplier

The Supplier is responsible for responding to RFQs and fulfilling Purchase Orders assigned to them.

Main responsibilities include:

- Viewing RFQs sent to the supplier.
- Submitting quotations.
- Updating submitted quotations before the RFQ deadline.
- Viewing Purchase Orders assigned to the supplier.
- Updating delivery status.
- Viewing delivery and order information related to the supplier.
- Viewing the shared Material Catalog as read-only reference data.
- Viewing supplier-specific notifications and limited reports.

Apart from the approved read-only global Material Catalog, a Supplier can only access records related to their own company and assigned transactions. Shared-catalog access does not grant `SupplierMaterial` management or buyer Project access.

---

## Multiple Roles per User

BuildPro allows a user to have more than one role.

For example, in a smaller construction company, the same user may act as both:

```text
Project / Company Manager
+
Procurement Officer
