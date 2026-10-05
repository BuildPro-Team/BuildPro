# BuildPro Role-Permission Matrix

This document defines the main permissions assigned to each user role in BuildPro.

BuildPro uses role-based access control (RBAC), where each role is granted access only to the functions required for its responsibilities.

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
| View Assigned Projects | ✅ | ✅ | ✅ | Limited |
| Create / Manage Projects | ✅ | ❌ | ❌ | ❌ |
| View Material Catalog | ✅ | ✅ | ✅ | ✅ |
| Manage Material Catalog | Limited | ❌ | ✅ | ❌ |
| Create Material Request | ❌ | ✅ | ❌ | ❌ |
| Edit Draft Material Request | ❌ | ✅ | ❌ | ❌ |
| View Material Request | ✅ | ✅ | ✅ | ❌ |
| Approve / Reject Material Request | ✅ | ❌ | ❌ | ❌ |
| Request Material Request Modification | ✅ | ❌ | ❌ | ❌ |
| Create RFQ | ❌ | ❌ | ✅ | ❌ |
| Select Suppliers for RFQ | ❌ | ❌ | ✅ | ❌ |
| Send RFQ | ❌ | ❌ | ✅ | ❌ |
| View RFQ | 👁️ | ❌ | ✅ | Own Only |
| Submit Quotation | ❌ | ❌ | ❌ | ✅ |
| Edit Quotation Before Deadline | ❌ | ❌ | ❌ | ✅ |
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
| View Notifications | ✅ | ✅ | ✅ | ✅ |

---

## Role Responsibilities

### Project / Company Manager

The Project / Company Manager is responsible for supervising projects and approving material requests.

Main responsibilities include:

- Managing construction projects.
- Reviewing Material Requests.
- Approving or rejecting Material Requests.
- Requesting modifications to Material Requests.
- Monitoring RFQs, quotations, Purchase Orders, and deliveries.
- Viewing dashboards and reports.
- Monitoring procurement performance.

The Manager can view procurement activities but does not directly create RFQs, submit quotations, or receive materials.

---

### Site Engineer

The Site Engineer is responsible for identifying material requirements at the construction site and verifying delivered materials.

Main responsibilities include:

- Creating Material Requests.
- Editing Material Requests while they are still in draft status.
- Monitoring Material Request status.
- Viewing relevant project and material information.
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
- Managing procurement-related material and supplier information.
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
- Viewing supplier-specific notifications and limited reports.

A Supplier can only access records related to their own company and assigned transactions.

---

## Multiple Roles per User

BuildPro allows a user to have more than one role.

For example, in a smaller construction company, the same user may act as both:

```text
Project / Company Manager
+
Procurement Officer