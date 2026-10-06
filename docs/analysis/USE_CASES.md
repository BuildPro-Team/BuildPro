# BuildPro Use Cases

This document defines the main use cases of BuildPro based on the approved project scope, user roles, module breakdown, and role-permission matrix.

The main actors are:

- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier
- System Administrator

---

# Use Case List

## Project / Company Manager

| ID | Use Case |
|---|---|
| UC-01 | Create Project |
| UC-02 | Update Project |
| UC-03 | Manage Project Members |
| UC-04 | Create Project Task |
| UC-05 | Update Project Task |
| UC-06 | Review Material Request |
| UC-07 | Approve Material Request |
| UC-08 | Reject Material Request |
| UC-09 | Request Material Request Modification |
| UC-10 | Monitor Procurement Activities |
| UC-11 | View Dashboard |

---

## Site Engineer

| ID | Use Case |
|---|---|
| UC-12 | View Assigned Projects |
| UC-13 | View and Update Assigned Tasks |
| UC-14 | Create Material Request |
| UC-15 | Edit Draft Material Request |
| UC-16 | Track Material Request Status |
| UC-17 | View Delivery Information |
| UC-18 | Receive Materials |
| UC-19 | Record Partial Delivery |
| UC-20 | Report Delivery Discrepancy |
| UC-21 | View Dashboard |

---

## Procurement Officer

| ID | Use Case |
|---|---|
| UC-22 | Manage Materials |
| UC-23 | Manage Suppliers |
| UC-24 | Review Approved Material Requests |
| UC-25 | Create RFQ |
| UC-26 | Select Suppliers for RFQ |
| UC-27 | Send RFQ |
| UC-28 | Review Supplier Quotations |
| UC-29 | Compare Quotations |
| UC-30 | Select Supplier |
| UC-31 | Create Purchase Order |
| UC-32 | Monitor Purchase Orders |
| UC-33 | Monitor Deliveries |
| UC-34 | View Dashboard |

---

## Supplier

| ID | Use Case |
|---|---|
| UC-35 | Manage Supplier Profile |
| UC-36 | Manage Supplier Catalog |
| UC-37 | View Assigned RFQs |
| UC-38 | Submit Quotation |
| UC-39 | Edit Quotation Before Deadline |
| UC-40 | View Assigned Purchase Orders |
| UC-41 | Update Delivery Status |
| UC-42 | View Supplier Dashboard |

---

## Shared Communication Use Cases

| ID | Use Case |
|---|---|
| UC-43 | Send Message |
| UC-44 | View Messages |
| UC-45 | View Notifications |

These use cases may be available to multiple business roles according to their permissions.

---

## System Administrator

| ID | Use Case |
|---|---|
| UC-46 | Manage User Accounts |
| UC-47 | Manage Company Accounts |
| UC-48 | Manage Roles and Permissions |
| UC-49 | Activate or Deactivate Accounts |
| UC-50 | Manage System Settings |
| UC-51 | Monitor Platform |
| UC-52 | View System Logs |

---

# Detailed Core Use Cases

The following use cases represent the main BuildPro business workflow.

---

## UC-14 — Create Material Request

### Primary Actor
Site Engineer

### Preconditions
- The Site Engineer is authenticated.
- The Site Engineer is assigned to an active project.
- The required materials exist in the system catalog or can be selected according to system rules.

### Main Flow
1. The Site Engineer opens an assigned project.
2. The Site Engineer selects a related task if applicable.
3. The Site Engineer chooses to create a new Material Request.
4. The Site Engineer selects one or more required materials.
5. The Site Engineer enters the required quantity for each material.
6. The Site Engineer specifies the required date.
7. The Site Engineer specifies the request priority.
8. The Site Engineer adds notes if necessary.
9. The Site Engineer submits the Material Request.
10. The system validates the entered information.
11. The system stores the Material Request.
12. The Material Request status becomes `Pending Approval`.
13. The Project / Company Manager receives a notification.

### Alternative Flows
- The Site Engineer may save the request as a draft.
- Invalid or missing data must be corrected before submission.

### Postconditions
- A Material Request is created.
- The request is waiting for Manager review.

---

## UC-07 — Approve Material Request

### Primary Actor
Project / Company Manager

### Preconditions
- The Manager is authenticated.
- A Material Request is in `Pending Approval` status.

### Main Flow
1. The Manager opens the list of pending Material Requests.
2. The Manager selects a request.
3. The system displays request details.
4. The Manager reviews the requested materials, quantities, priority, and required date.
5. The Manager approves the Material Request.
6. The system records the approval decision.
7. The system records the approving user and timestamp.
8. The Material Request status becomes `Approved`.
9. The Procurement Officer is notified.

### Alternative Flows
- The Manager may reject the request.
- The Manager may return the request for modification.

### Postconditions
- The approved request becomes available for procurement processing.

---

## UC-25 — Create RFQ

### Primary Actor
Procurement Officer

### Preconditions
- The Procurement Officer is authenticated.
- At least one approved Material Request is available.

### Main Flow
1. The Procurement Officer opens an approved Material Request.
2. The Procurement Officer chooses to create an RFQ.
3. The system loads the relevant materials and quantities.
4. The Procurement Officer reviews the RFQ information.
5. The Procurement Officer defines the quotation deadline.
6. The Procurement Officer selects one or more suppliers.
7. The Procurement Officer confirms the RFQ.
8. The system creates the RFQ.
9. The RFQ is sent to the selected suppliers.
10. Suppliers receive notifications.

### Postconditions
- An RFQ is created and distributed to selected suppliers.

---

## UC-38 — Submit Quotation

### Primary Actor
Supplier

### Preconditions
- The Supplier is authenticated.
- The Supplier has received an RFQ.
- The RFQ submission deadline has not passed.

### Main Flow
1. The Supplier opens an assigned RFQ.
2. The Supplier reviews requested materials and quantities.
3. The Supplier enters the unit price for available materials.
4. The Supplier specifies available quantities.
5. The Supplier specifies expected delivery time.
6. The Supplier specifies payment terms.
7. The Supplier adds notes if necessary.
8. The Supplier submits the quotation.
9. The system validates and stores the quotation.
10. The Procurement Officer receives a notification.

### Alternative Flows
- The Supplier may save the quotation before final submission.
- The Supplier may update the quotation before the RFQ deadline if allowed.

### Postconditions
- The supplier quotation is stored and available for comparison.

---

## UC-29 — Compare Quotations

### Primary Actor
Procurement Officer

### Preconditions
- The Procurement Officer is authenticated.
- At least two quotations or available supplier responses exist for the RFQ.

### Main Flow
1. The Procurement Officer opens an RFQ.
2. The system displays all submitted quotations.
3. The system presents quotations in a comparison view.
4. The Procurement Officer compares:
   - Price
   - Available quantity
   - Delivery time
   - Payment terms
5. The Procurement Officer reviews supplier information.
6. The Procurement Officer identifies the preferred supplier or suppliers.

### Postconditions
- Supplier quotations have been reviewed and are ready for supplier selection.

---

## UC-30 — Select Supplier

### Primary Actor
Procurement Officer

### Preconditions
- Quotations have been reviewed.
- The RFQ is still open for supplier selection.

### Main Flow
1. The Procurement Officer selects the preferred quotation.
2. The Procurement Officer may record a selection note.
3. The system records the selected supplier and quotation.
4. The RFQ status is updated.
5. The selected quotation becomes available for Purchase Order creation.

### Alternative Flow
- More than one supplier may be selected when materials are divided between suppliers.

### Postconditions
- One or more suppliers are selected for the RFQ.

---

## UC-31 — Create Purchase Order

### Primary Actor
Procurement Officer

### Preconditions
- At least one supplier has been selected.
- A valid supplier quotation exists.

### Main Flow
1. The Procurement Officer selects the awarded supplier quotation.
2. The system loads supplier, material, quantity, and price information.
3. The Procurement Officer reviews the Purchase Order details.
4. The Procurement Officer confirms the Purchase Order.
5. The system generates a unique Purchase Order.
6. The system calculates the total amount.
7. The Purchase Order is assigned to the supplier.
8. The supplier receives a notification.

### Alternative Flow
- One RFQ may generate multiple Purchase Orders when different suppliers are selected.

### Postconditions
- One or more Purchase Orders are created.

---

## UC-41 — Update Delivery Status

### Primary Actor
Supplier

### Preconditions
- The Supplier has an active Purchase Order.

### Main Flow
1. The Supplier opens an assigned Purchase Order.
2. The Supplier updates the delivery status.

Possible statuses may include:

- Confirmed
- Preparing
- Dispatched
- Partially Delivered
- Delivered

3. The Supplier may update the expected delivery date.
4. The system saves the new status.
5. Relevant users receive notifications.

### Postconditions
- Delivery status is updated and visible to authorized users.

---

## UC-18 — Receive Materials

### Primary Actor
Site Engineer

### Preconditions
- A delivery exists for an assigned project.
- The Site Engineer is authorized to receive the delivery.

### Main Flow
1. The Site Engineer opens the delivery.
2. The system displays ordered materials and quantities.
3. The Site Engineer enters the actual quantity received.
4. The system compares received quantities with ordered quantities.
5. The Site Engineer confirms the received materials.
6. The system stores the receiving information.
7. The Purchase Order delivery status is updated.

### Alternative Flows
- The delivery may be partial.
- The received quantity may be different from the ordered quantity.
- Materials may be damaged, incorrect, or rejected.

### Postconditions
- Received quantities are recorded.
- Remaining quantities are recalculated when necessary.

---

## UC-20 — Report Delivery Discrepancy

### Primary Actor
Site Engineer

### Preconditions
- A delivery is being received or has recently been received.

### Main Flow
1. The Site Engineer identifies a delivery problem.
2. The Site Engineer selects the discrepancy type.

Possible types include:

- Short Quantity
- Damaged Material
- Incorrect Material
- Rejected Material
- Quality Issue

3. The Site Engineer enters a description.
4. The Site Engineer may attach supporting images or documents.
5. The system links the discrepancy to the related:
   - Project
   - Purchase Order
   - Delivery
   - Supplier
6. The system stores the discrepancy.
7. Relevant users are notified.

### Postconditions
- The delivery problem becomes part of the procurement history.

---

## UC-43 — Send Message

### Primary Actors
- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier

### Preconditions
- The user is authenticated.
- The user has permission to communicate with the selected participant.

### Main Flow
1. The user opens a conversation.
2. The user enters a message.
3. The user sends the message.
4. The system stores the message.
5. The recipient receives a notification.

### Postconditions
- The message becomes available in the conversation history.

---

## UC-45 — View Notifications

### Primary Actor
Any authenticated user

### Main Flow
1. The user opens the notification center.
2. The system displays relevant notifications.
3. The user opens a notification.
4. The system may redirect the user to the related record.

Examples include:

- Material Request awaiting approval
- Approval decision
- New RFQ
- New quotation
- Purchase Order issued
- Delivery status updated
- Task updated

---

# Use Case Relationships

Some important use case relationships include:

```text
Create Material Request
        ↓
Approve Material Request
        ↓
Create RFQ
        ↓
Submit Quotation
        ↓
Compare Quotations
        ↓
Select Supplier
        ↓
Create Purchase Order
        ↓
Update Delivery Status
        ↓
Receive Materials
        ↓
Report Delivery Discrepancy (if required)
