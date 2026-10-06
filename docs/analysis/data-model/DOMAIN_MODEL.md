# BuildPro Domain Model

## 1. Purpose

This document defines the core business entities of BuildPro and the relationships between them.

The domain model is derived from the approved BuildPro scope, system modules, actors, use cases, and business rules.

It represents the business structure of the system before designing the physical database schema.

BuildPro covers the following main business flow:

Project & Task Management  
→ Material Requirements  
→ Material Request  
→ Manager Approval  
→ RFQ  
→ Supplier Quotations  
→ Quotation Comparison  
→ Supplier Selection  
→ Purchase Order  
→ Delivery  
→ Material Receiving

The platform also supports supplier catalogs, messaging, notifications, and dashboards.

---

# 2. Core Domain Areas

The BuildPro domain is divided into the following areas:

1. Identity and Access
2. Project Management
3. Materials Management
4. Supplier Catalog
5. Material Requests and Approval
6. RFQ Management
7. Quotations and Supplier Selection
8. Purchase Orders
9. Delivery and Receiving
10. Messaging
11. Notifications

---

# 3. Identity and Access

## 3.1 User

Represents a person who can access BuildPro.

Examples:

- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier User
- System Administrator

### Main Information

- User ID
- Full Name
- Email
- Phone Number
- Password / Authentication Information
- Account Status
- Created Date

### Business Rules

- A user may have multiple roles.
- Access to system functionality depends on assigned roles and permissions.
- A user account can be activated or deactivated.

---

## 3.2 Role

Represents a business responsibility assigned to a user.

### Initial Roles

- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier
- System Administrator

### Relationship

A User may have one or more Roles.

A Role may be assigned to multiple Users.

Therefore:

User ↔ Role = Many-to-Many

---

# 4. Project Management

## 4.1 Project

Represents a construction project managed through BuildPro.

### Main Information

- Project ID
- Project Name
- Description
- Location
- Start Date
- Expected End Date
- Project Status
- Created By

### Relationships

- A Project can contain many Tasks.
- A Project can contain many Material Requests.
- Multiple users may participate in a Project.

---

## 4.2 Project Member

Represents the assignment of a user to a specific project.

This entity allows BuildPro to determine which users participate in each project.

### Main Information

- Project
- User
- Project Role
- Assignment Date
- Membership Status

### Relationships

Project → Project Member = One-to-Many

User → Project Member = One-to-Many

This allows a User to participate in multiple Projects.

---

## 4.3 Task

Represents a construction-related task within a project.

Examples:

- Foundation Work
- Concrete Casting
- Electrical Installation
- Plumbing Work
- Wall Construction

### Main Information

- Task ID
- Project ID
- Task Name
- Description
- Assigned User
- Start Date
- Due Date
- Priority
- Status

### Relationships

- A Project can have many Tasks.
- A Task belongs to one Project.
- A Task may require multiple Materials.
- A Material may be required by multiple Tasks.

---

# 5. Materials Management

## 5.1 Material

Represents a construction material known to the BuildPro platform.

Examples:

- Cement
- Steel
- Sand
- Blocks
- Pipes
- Electrical Cables

### Main Information

- Material ID
- Material Name
- Category
- Description
- Unit of Measurement

### Relationships

A Material may:

- be required by Tasks,
- appear in Supplier Catalogs,
- appear in Material Requests,
- appear in RFQs,
- appear in Quotations,
- appear in Purchase Orders,
- appear in Deliveries.

---

## 5.2 Task Material Requirement

Represents a material requirement associated with a project task.

Example:

Task:

Concrete Casting

Required Materials:

- Cement — 500 bags
- Steel — 3 tons

### Main Information

- Task
- Material
- Required Quantity
- Unit
- Notes

### Relationships

Task → Task Material Requirement = One-to-Many

Material → Task Material Requirement = One-to-Many

This entity connects project/task management with the procurement process.

---

# 6. Supplier Management and Catalog

## 6.1 Supplier

Represents a construction material supplier registered in BuildPro.

### Main Information

- Supplier ID
- Supplier / Business Name
- Contact Information
- Address
- Account Status
- Registration Date

### Relationships

A Supplier can:

- manage catalog items,
- receive RFQs,
- submit Quotations,
- receive Purchase Orders,
- manage Deliveries.

---

## 6.2 Supplier Catalog Item

Represents a material offered by a supplier.

The supplier catalog acts as a digital material catalog and not as a complete e-commerce marketplace.

### Main Information

- Catalog Item ID
- Supplier ID
- Material ID
- Supplier Material Name
- Description
- Unit
- Reference Price
- Availability Status

### Relationships

Supplier → Supplier Catalog Item = One-to-Many

Material → Supplier Catalog Item = One-to-Many

This means the same Material may be offered by multiple Suppliers.

---

# 7. Material Request and Approval

## 7.1 Material Request

Represents a formal request for materials required by a construction project.

A Material Request is normally created by the Site Engineer.

### Main Information

- Material Request ID
- Project ID
- Related Task
- Requested By
- Request Date
- Required Date
- Status
- Notes

### Typical Status

- Draft
- Pending Approval
- Approved
- Rejected
- In Procurement
- Completed

### Business Rules

- Every Material Request must be approved before entering the procurement process.
- The Project / Company Manager is responsible for approving or rejecting the request.
- A Material Request may contain multiple materials.

---

## 7.2 Material Request Item

Represents an individual material inside a Material Request.

Example:

Material Request MR-001:

- Cement — 500 bags
- Steel — 3 tons
- Blocks — 1000 units

### Main Information

- Material Request
- Material
- Requested Quantity
- Unit
- Notes

### Relationships

Material Request → Material Request Item = One-to-Many

Material → Material Request Item = One-to-Many

---

## 7.3 Material Request Approval

Represents the approval decision made for a Material Request.

### Main Information

- Material Request
- Reviewed By
- Decision
- Decision Date
- Comment

### Possible Decisions

- Approved
- Rejected

### Business Rule

An approved Material Request may proceed to procurement.

---

# 8. RFQ Management

## 8.1 RFQ

RFQ stands for Request for Quotation.

It represents a formal request sent by the Procurement Officer to selected suppliers asking them to provide quotations for required materials.

### Main Information

- RFQ ID
- Project ID
- Source Material Request
- Created By
- Created Date
- Submission Deadline
- Status
- Notes

### Typical Status

- Draft
- Open
- Closed
- Awarded
- Cancelled

### Relationships

- An RFQ originates from an approved material requirement/request.
- An RFQ contains one or more RFQ Items.
- An RFQ may be sent to multiple Suppliers.
- An RFQ may receive multiple Quotations.

---

## 8.2 RFQ Item

Represents a material requested within an RFQ.

### Main Information

- RFQ
- Material
- Required Quantity
- Unit
- Specifications

### Relationships

RFQ → RFQ Item = One-to-Many

Material → RFQ Item = One-to-Many

---

## 8.3 RFQ Supplier

Represents a Supplier invited to participate in an RFQ.

### Main Information

- RFQ
- Supplier
- Invitation Date
- Invitation Status

### Relationships

RFQ ↔ Supplier = Many-to-Many

This relationship is represented through RFQ Supplier.

---

# 9. Quotations and Supplier Selection

## 9.1 Quotation

Represents a supplier's commercial response to an RFQ.

### Main Information

- Quotation ID
- RFQ ID
- Supplier ID
- Submission Date
- Valid Until
- Total Amount
- Expected Delivery Date
- Status
- Supplier Notes

### Relationships

- An RFQ may receive multiple Quotations.
- A Supplier may submit Quotations for multiple RFQs.
- A Quotation contains multiple Quotation Items.

---

## 9.2 Quotation Item

Represents the supplier's offer for a specific RFQ item.

### Main Information

- Quotation
- RFQ Item
- Offered Quantity
- Unit Price
- Total Price
- Availability
- Expected Delivery Time
- Notes

### Relationships

Quotation → Quotation Item = One-to-Many

RFQ Item → Quotation Item = One-to-Many

---

## 9.3 Supplier Selection

Represents the procurement decision made after comparing supplier quotations.

### Main Information

- RFQ
- Selected Quotation
- Selected Supplier
- Selected By
- Selection Date
- Selection Notes

### Business Rules

- The Procurement Officer compares supplier quotations.
- The Procurement Officer selects the supplier.
- Supplier selection does not require an additional Manager approval.
- Different suppliers may be selected for different RFQ items.

This allows one RFQ to result in multiple Purchase Orders.

---

# 10. Purchase Order Management

## 10.1 Purchase Order

Represents the formal order issued to a selected supplier.

### Main Information

- Purchase Order ID
- Project ID
- RFQ ID
- Supplier ID
- Created By
- Order Date
- Expected Delivery Date
- Total Amount
- Status
- Notes

### Typical Status

- Draft
- Issued
- Accepted
- Partially Delivered
- Delivered
- Completed
- Cancelled

### Business Rules

- A Purchase Order belongs to one Supplier.
- One RFQ may produce multiple Purchase Orders.
- One Purchase Order may contain multiple materials.
- One Purchase Order may have multiple Deliveries.

---

## 10.2 Purchase Order Item

Represents a material ordered within a Purchase Order.

### Main Information

- Purchase Order
- Material
- Ordered Quantity
- Unit
- Unit Price
- Total Price

### Relationships

Purchase Order → Purchase Order Item = One-to-Many

Material → Purchase Order Item = One-to-Many

---

# 11. Delivery and Receiving

## 11.1 Delivery

Represents a shipment made by a Supplier against a Purchase Order.

### Main Information

- Delivery ID
- Purchase Order ID
- Supplier ID
- Delivery Date
- Delivery Status
- Tracking / Reference Information
- Supplier Notes

### Relationships

Purchase Order → Delivery = One-to-Many

A Purchase Order may therefore be fulfilled through multiple deliveries.

---

## 11.2 Delivery Item

Represents a material included in a Delivery.

### Main Information

- Delivery
- Purchase Order Item
- Delivered Quantity
- Unit

### Relationships

Delivery → Delivery Item = One-to-Many

---

## 11.3 Receiving Record

Represents the verification of a delivery at the construction site.

The Site Engineer records what was actually received.

### Main Information

- Receiving Record ID
- Delivery ID
- Received By
- Receiving Date
- Receiving Status
- Notes

### Possible Status

- Fully Received
- Partially Received
- Received With Discrepancy
- Rejected

### Relationships

A Receiving Record belongs to a Delivery.

---

## 11.4 Receiving Item

Represents the verified quantity of each delivered material.

### Main Information

- Receiving Record
- Delivery Item
- Received Quantity
- Accepted Quantity
- Rejected Quantity
- Discrepancy Quantity
- Discrepancy Reason
- Notes

### Example

Purchase Order:

500 cement bags

Supplier Delivery:

500 bags

Actual Site Receiving:

480 accepted bags

20 bags missing or rejected

The discrepancy is recorded by BuildPro and becomes part of the procurement history.

---

# 12. Messaging

## 12.1 Conversation

Represents a communication context between BuildPro users.

A conversation may be associated with a business object such as:

- Project
- Material Request
- RFQ
- Purchase Order
- Delivery

### Main Information

- Conversation ID
- Context Type
- Context Reference
- Created Date

---

## 12.2 Conversation Participant

Represents a User participating in a Conversation.

### Main Information

- Conversation
- User
- Joined Date

### Relationships

Conversation ↔ User = Many-to-Many

---

## 12.3 Message

Represents a message sent within a Conversation.

### Main Information

- Message ID
- Conversation ID
- Sender
- Message Content
- Sent Date
- Read Status

### Relationships

Conversation → Message = One-to-Many

User → Message = One-to-Many

---

# 13. Notifications

## 13.1 Notification

Represents a system-generated notification delivered to a User.

### Example Events

- Material Request submitted
- Material Request approved or rejected
- RFQ received
- New Quotation submitted
- Purchase Order issued
- Delivery status updated
- Materials received
- Task updated
- New message received

### Main Information

- Notification ID
- User ID
- Notification Type
- Title
- Message
- Related Entity
- Created Date
- Read Status

### Relationships

User → Notification = One-to-Many

---

# 14. Core Domain Relationships

The main BuildPro relationships can be summarized as:

Project
→ Tasks
→ Task Material Requirements

Project
→ Material Requests
→ Material Request Items
→ Approval
→ RFQ
→ RFQ Items
→ Invited Suppliers
→ Quotations
→ Quotation Items
→ Supplier Selection
→ Purchase Orders
→ Purchase Order Items
→ Deliveries
→ Delivery Items
→ Receiving Records
→ Receiving Items

Supplier
→ Supplier Catalog Items

User
↔ Roles

User
↔ Projects

Users
↔ Conversations
→ Messages

User
→ Notifications

---

# 15. Key Cardinalities

| Relationship | Cardinality |
|---|---|
| User ↔ Role | Many-to-Many |
| User ↔ Project | Many-to-Many |
| Project → Task | One-to-Many |
| Task ↔ Material | Many-to-Many through Task Material Requirement |
| Supplier ↔ Material | Many-to-Many through Supplier Catalog Item |
| Project → Material Request | One-to-Many |
| Material Request → Material Request Item | One-to-Many |
| Material Request → Approval | One-to-One for the current workflow |
| RFQ → RFQ Item | One-to-Many |
| RFQ ↔ Supplier | Many-to-Many through RFQ Supplier |
| RFQ → Quotation | One-to-Many |
| Quotation → Quotation Item | One-to-Many |
| RFQ → Purchase Order | One-to-Many |
| Supplier → Purchase Order | One-to-Many |
| Purchase Order → Purchase Order Item | One-to-Many |
| Purchase Order → Delivery | One-to-Many |
| Delivery → Delivery Item | One-to-Many |
| Delivery → Receiving Record | One-to-One for the current workflow |
| Conversation ↔ User | Many-to-Many |
| Conversation → Message | One-to-Many |
| User → Notification | One-to-Many |

---

# 16. Important Business Rules

1. Every Material Request requires Manager approval before procurement begins.

2. The Procurement Officer is responsible for creating RFQs and selecting suppliers.

3. Supplier selection does not require an additional Manager approval.

4. An RFQ may be sent to multiple Suppliers.

5. Suppliers submit Quotations in response to RFQs.

6. Different Suppliers may be selected for different items within the same RFQ.

7. Therefore, one RFQ may produce multiple Purchase Orders.

8. Each Purchase Order belongs to one Supplier.

9. One Purchase Order may be fulfilled through multiple Deliveries.

10. The Site Engineer verifies the materials actually received at the project site.

11. Partial deliveries and quantity discrepancies must be recorded.

12. A User may have multiple Roles.

13. Project Tasks may be associated with required Materials.

14. Supplier Catalogs provide material information and reference pricing but do not represent a full e-commerce marketplace.

15. Messaging may be associated with procurement and project business contexts.

16. Notifications are generated from important system events.

---

# 17. Domain Model Boundary

The current BuildPro domain model intentionally excludes:

- Payroll
- Human Resources Management
- Full Accounting
- Tax Management
- Full Inventory ERP
- Construction Equipment Maintenance
- Manufacturing Management
- Full Construction Scheduling
- General CRM
- Full E-commerce Marketplace

These areas are outside the current BuildPro project scope.

---

# 18. Next Design Step

After reviewing and approving this domain model, the identified entities and relationships will be used to design the BuildPro Entity Relationship Diagram (ERD).

The ERD will define:

- Database entities
- Primary keys
- Foreign keys
- Relationship cardinalities
- Associative entities
- Data integrity constraints

The physical database implementation will be designed after the ERD is validated.
