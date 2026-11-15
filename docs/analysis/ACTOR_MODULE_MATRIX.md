# BuildPro Actor-Module Matrix

This document defines how each main user role interacts with the main BuildPro modules.

## SEC-08 Decision Record — Material Catalog

**Status: APPROVED on 2026-10-25.** The project owner confirmed that Ahmad and Alaa agreed to **Option A — Global Shared Material Catalog** for GitHub Issue #12. Alaa's agreement was communicated privately outside GitHub, not as a GitHub review. This is a policy record, not implementation or verification evidence.

`MaterialCategory` and `Material` are one global shared catalog. Authenticated Managers, Site Engineers, Procurement Officers and Suppliers may read it; only Procurement Officers may create/update it. Managers, Site Engineers and Suppliers are read-only, and System Administrator status grants no automatic catalog management authority. Referenced-material semantic protection and the MVP deletion exclusion apply. `SupplierMaterial` remains a separate feature. Duplicate keys, validation limits, Unicode normalization and safe-update/conflict rules are approved in the [Material Catalog Database Contract](../design/MATERIAL_CATALOG_DATABASE_CONTRACT.md). Domain, EF/PostgreSQL persistence, the eight authorized GET/POST/PATCH APIs, and React/Android-first Flutter catalog experiences are implemented. The fail-closed reference guard covers every currently implemented Material FK; future Material-reference features must extend that coverage and its tests. DELETE remains unimplemented. No new entity, `organization_id` or ERD change is approved here. Current delivery evidence is recorded in the [Material Catalog report](../implementation/MATERIAL_CATALOG_DELIVERY.md).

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
| Material Management | 👁️ | 👁️ | ✅ | 👁️ | ❌ |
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
- Shared Material Catalog (read-only)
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
- Shared Material Catalog (read-only)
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

- Shared Material Catalog management
- Supplier Catalog (separate feature)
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

- Shared Material Catalog (read-only)
- Supplier Profile and Catalog (separate `SupplierMaterial` feature)
- RFQs assigned to the supplier
- Supplier Quotations
- Purchase Orders assigned to the supplier
- Delivery Status
- Messaging
- Notifications
- Supplier Dashboard

Apart from the approved read-only global Material Catalog, the Supplier can only access records related to their own organization and assigned procurement transactions. Shared-catalog access does not grant buyer Project access.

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

The System Administrator does not normally participate in business procurement decisions such as approving Material Requests, selecting suppliers, receiving materials or managing the shared Material Catalog. System Administrator status alone grants no catalog management authority.

---

# Notes

- A user may have more than one role.
- If a user has multiple roles, their effective permissions are the combination of the permissions assigned to those roles.
- Supplier access is restricted to supplier-specific records except for the approved read-only global Material Catalog.
- System Administrator access should remain separate from normal procurement business decisions and does not imply shared-catalog management.
- The `Supplier Store / Catalog` row represents the separate `SupplierMaterial` feature; SEC-08 does not define or implement that feature.
- Detailed permissions are defined separately in the Role-Permission Matrix.
