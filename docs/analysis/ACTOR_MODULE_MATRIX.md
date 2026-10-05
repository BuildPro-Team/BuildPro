# BuildPro Actor-Module Matrix

This document defines how each main user role interacts with the main BuildPro modules.

## Main Actors

- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier
- System Administrator

## Access Legend

| Symbol | Meaning |
|---|---|
| ✅ | Main user of the module / full business interaction |
| 👁️ | View or monitor only |
| Limited | Limited access based on assigned records or responsibilities |
| Own Only | Access only to records related to the current supplier |
| ❌ | No direct access |

---

## Actor-Module Matrix

| Module | Project / Company Manager | Site Engineer | Procurement Officer | Supplier | System Administrator |
|---|:---:|:---:|:---:|:---:|:---:|
| Project Management | ✅ | 👁️ | 👁️ | Limited | 👁️ |
| Task Management | ✅ | ✅ | 👁️ | ❌ | 👁️ |
| Material Management | 👁️ | ✅ | ✅ | Limited | 👁️ |
| Supplier Store / Catalog | 👁️ | 👁️ | ✅ | ✅ | 👁️ |
| Material Request Management | 👁️ | ✅ | ✅ | ❌ | 👁️ |
| Approval Workflow | ✅ | Limited | 👁️ | ❌ | 👁️ |
| RFQ Management | 👁️ | ❌ | ✅ | Own Only | 👁️ |
| Supplier Quotation Management | 👁️ | ❌ | ✅ | ✅ | 👁️ |
| Quotation Comparison | 👁️ | ❌ | ✅ | ❌ | 👁️ |
| Purchase Order Management | 👁️ | 👁️ | ✅ | Own Only | 👁️ |
| Delivery Management | 👁️ | 👁️ | ✅ | ✅ | 👁️ |
| Site Receiving & Verification | 👁️ | ✅ | 👁️ | ❌ | 👁️ |
| Messaging System | ✅ | ✅ | ✅ | ✅ | Limited |
| Notification System | ✅ | ✅ | ✅ | ✅ | ✅ |
| Dashboards & Monitoring | ✅ | ✅ | ✅ | ✅ | ✅ |

---

# Role Interaction Summary

## Project / Company Manager

The Project / Company Manager mainly interacts with:

- Project Management
- Task Management
- Material Request Approval
- Procurement Monitoring
- Quotation Monitoring
- Purchase Order Monitoring
- Delivery Monitoring
- Messaging
- Notifications
- Dashboards

The Manager mainly supervises and approves activities and does not directly perform supplier quotation or delivery operations.

---

## Site Engineer

The Site Engineer mainly interacts with:

- Project Tasks
- Material Requirements
- Material Requests
- Material Catalog
- Delivery Information
- Site Receiving
- Delivery Verification
- Delivery Discrepancies
- Messaging
- Notifications
- Dashboard

The Site Engineer is mainly responsible for identifying material needs and verifying materials received at the construction site.

---

## Procurement Officer

The Procurement Officer mainly interacts with:

- Material Management
- Supplier Catalog
- Approved Material Requests
- RFQs
- Supplier Quotations
- Quotation Comparison
- Supplier Selection
- Purchase Orders
- Delivery Monitoring
- Messaging
- Notifications
- Procurement Dashboard

The Procurement Officer is the main actor responsible for managing the procurement workflow after a Material Request is approved.

---

## Supplier

The Supplier mainly interacts with:

- Supplier Profile and Catalog
- RFQs assigned to the supplier
- Supplier Quotations
- Purchase Orders assigned to the supplier
- Delivery Status
- Messaging
- Notifications
- Supplier Dashboard

The Supplier can only access records related to their own organization and assigned procurement transactions.

---

## System Administrator

The System Administrator mainly manages the platform itself.

The System Administrator is responsible for:

- User account management
- Company account management
- System roles and permissions
- Platform configuration
- Account activation and deactivation
- Platform monitoring
- System logs
- System-level notifications

The System Administrator does not normally participate in business procurement decisions such as approving Material Requests, selecting suppliers, or receiving materials.

---

# Notes

- A user may have more than one role.
- If a user has multiple roles, their effective permissions are the combination of the permissions assigned to those roles.
- Supplier access is restricted to supplier-specific records.
- System Administrator access should remain separate from normal procurement business decisions.
- Detailed permissions are defined separately in the Role-Permission Matrix.
