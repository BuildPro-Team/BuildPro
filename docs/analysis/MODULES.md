# BuildPro Module Breakdown

This document defines the main functional modules of BuildPro and explains the purpose and responsibility of each module.

## 1. Project Management

### Purpose
Manage construction projects and provide the main context for tasks, material requests, procurement activities, deliveries, and users.

### Main Functions
- Create and update construction projects.
- Assign users to projects.
- Track project status.
- View project-related procurement activities.
- Associate tasks, material requests, RFQs, purchase orders, and deliveries with a project.

### Main Actors
- Project / Company Manager
- Site Engineer
- Procurement Officer

---

## 2. Task Management

### Purpose
Organize project activities and connect construction tasks with their required materials.

### Main Functions
- Create project tasks.
- Assign tasks to project members.
- Define task status and due date under the current product-approved Task model.
- Associate required materials with a task.
- Track task progress.
- Create or initiate a Material Request based on task requirements.

### Main Actors
- Project / Company Manager
- Site Engineer

**Current Issue #23 authority:** The [Task Management contract](../design/TASK_MANAGEMENT_CONTRACT.md) records the product-approved six-field Task model with no priority and the `NOT_STARTED -> IN_PROGRESS -> COMPLETED` lifecycle. Independent technical/security/database approval remains pending. The authorized Draft implements the Task workflow and the optional same-Project MR-D05 link. [Implementation evidence](../implementation/TASK_MANAGEMENT_MVP.md)

---

## 3. Material Management

### Purpose
Maintain a centralized catalog of construction materials used across projects and procurement activities.

### Main Functions
- Create and manage materials.
- Define material categories.
- Define units of measurement.
- Store material specifications and descriptions.
- Search and filter materials.
- Link materials to tasks, requests, RFQs, quotations, and purchase orders.

### Main Actors
- Site Engineer
- Procurement Officer
- Project / Company Manager

---

## 4. Supplier Store / Catalog

### Purpose
Provide structured information about suppliers and the materials they can provide.

### Main Functions
- Manage supplier profiles.
- Manage supplier material listings.
- Define available material categories.
- Store material availability and supplier-specific information.
- Search suppliers based on material category.
- Support supplier selection during procurement.

### Main Actors
- Supplier
- Procurement Officer
- Project / Company Manager

---

## 5. Material Request Management

### Purpose
Allow Site Engineers to formally request the materials required for construction activities.

### Main Functions
- Create Material Requests.
- Add one or more materials to a request.
- Specify quantities.
- Define priority and required date.
- Add notes.
- Link the request to a project and optionally a task.
- Track Material Request status.

### Main Actors
- Site Engineer
- Project / Company Manager
- Procurement Officer

---

## 6. Approval Workflow

### Purpose
Ensure that Material Requests are reviewed before entering the procurement process.

### Main Functions
- Review submitted Material Requests.
- Approve requests.
- Reject requests.
- Return requests for modification.
- Record approval comments.
- Record approver and timestamp.
- Notify relevant users about the decision.

### Main Actors
- Project / Company Manager
- Site Engineer

---

## 7. RFQ Management

### Purpose
Allow the Procurement Officer to request quotations from selected suppliers for approved material requirements.

### Main Functions
- Create RFQs from approved Material Requests.
- Select suppliers.
- Add materials and quantities.
- Define quotation deadline.
- Send RFQs to suppliers.
- Track RFQ status.

### Main Actors
- Procurement Officer
- Supplier
- Project / Company Manager

---

## 8. Supplier Quotation Management

### Purpose
Allow suppliers to respond to RFQs with commercial and delivery information.

### Main Functions
- View assigned RFQs.
- Submit quotations.
- Define unit prices.
- Specify available quantities.
- Specify delivery time.
- Specify payment terms.
- Add notes.
- Update quotation before deadline.

### Main Actors
- Supplier
- Procurement Officer

---

## 9. Quotation Comparison

### Purpose
Provide the Procurement Officer with a structured view for comparing supplier offers.

### Main Functions
- View quotations for the same RFQ.
- Compare prices.
- Compare available quantities.
- Compare delivery times.
- Compare payment terms.
- Select one or more suppliers.
- Record supplier selection.

### Main Actors
- Procurement Officer
- Project / Company Manager (View Only)

---

## 10. Purchase Order Management

### Purpose
Create and manage formal purchase orders based on selected supplier quotations.

### Main Functions
- Create Purchase Orders.
- Link Purchase Orders to selected quotations.
- Support multiple Purchase Orders from one RFQ.
- Store materials, quantities, prices, and supplier information.
- Track Purchase Order status.
- Allow suppliers to view assigned Purchase Orders.

### Main Actors
- Procurement Officer
- Supplier
- Project / Company Manager

---

## 11. Delivery and Receiving Management

### Purpose
Track supplier deliveries and verify received materials at the construction site.

### Main Functions
- Update delivery status.
- Track expected delivery date.
- Support multiple or partial deliveries.
- Record actual received quantities.
- Compare ordered and received quantities.
- Report shortages, damaged materials, incorrect materials, or rejected materials.
- Record delivery notes and supporting information.

### Main Actors
- Supplier
- Site Engineer
- Procurement Officer
- Project / Company Manager

---

## 12. Messaging System

### Purpose
Provide communication between project stakeholders within the context of BuildPro.

### Main Functions
- Send and receive messages.
- Support conversations between authorized users.
- Link conversations to relevant project activities where appropriate.
- Allow communication related to RFQs, Purchase Orders, deliveries, and project tasks.

### Main Actors
- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier

---

## 13. Notification System

### Purpose
Notify users about important events and required actions.

### Main Functions
- Notify Managers about Material Requests awaiting approval.
- Notify Site Engineers about approval decisions.
- Notify Suppliers about new RFQs.
- Notify Procurement Officers about submitted quotations.
- Notify Suppliers about Purchase Orders.
- Notify relevant users about delivery updates.
- Notify users about task-related updates where necessary.

### Main Actors
- All system users

---

## 14. Dashboards and Monitoring

### Purpose
Provide role-based summaries of system activity and pending actions.

### Main Functions
- Display project status.
- Display assigned tasks.
- Display pending Material Requests.
- Display open RFQs.
- Display pending quotations.
- Display active Purchase Orders.
- Display upcoming or delayed deliveries.
- Display role-specific procurement information.

### Main Actors
- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier

---

# Module Relationships

The main functional relationship between BuildPro modules is:

```text
Project
   ↓
Task
   ↓
Required Materials
   ↓
Material Request
   ↓
Approval
   ↓
RFQ
   ↓
Supplier Quotations
   ↓
Quotation Comparison
   ↓
Supplier Selection
   ↓
Purchase Order
   ↓
Delivery
   ↓
Receiving and Verification
