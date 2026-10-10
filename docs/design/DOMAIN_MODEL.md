# BuildPro Domain Model

This document defines the main business entities of BuildPro and the relationships between them.

The Domain Model is derived from the approved system scope, modules, user roles, and use cases.

The purpose of this model is to define the business structure of the system before creating the detailed Entity Relationship Diagram (ERD) and database schema.

---

## 1. Organization

Represents an organization using BuildPro.

An organization may represent:

- A Construction Company
- A Material Supplier

### Main Responsibilities

- Own users and business data.
- Participate in construction procurement activities.
- Provide organizational context for projects or supplier operations.

---

## 2. User

Represents a person who has an account in BuildPro.

Examples:

- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier User
- System Administrator

A user may have more than one role.

---

## 3. Role

Represents a system role assigned to users.

Main roles include:

- Project / Company Manager
- Site Engineer
- Procurement Officer
- Supplier
- System Administrator

---

## 4. User Role

Represents the relationship between a User and a Role.

This entity supports assigning multiple roles to the same user.

Example:

A user may be both:

- Project / Company Manager
- Procurement Officer

---

## 5. Project

Represents a construction project managed through BuildPro.

A project may contain:

- Project members
- Tasks
- Material requirements
- Material Requests
- RFQs
- Purchase Orders
- Deliveries

---

## 6. Project Member

Represents the assignment of a user to a specific project.

This allows users such as Site Engineers, Managers, and Procurement Officers to participate in one or more projects.

---

## 7. Task

Represents a construction activity within a project.

Examples:

- Foundation Work
- Ground Floor Concrete
- Electrical Installation
- Tiling Work

A task may require one or more construction materials.

---

## 8. Task Material Requirement

Represents a material required to complete a specific project task.

Example:

Task:
Ground Floor Concrete

Required Materials:
- Cement — 500 Bags
- Steel — 3 Tons
- Sand — 20 m³

This entity connects Task and Material.

---

## 9. Material

Represents a construction material used in projects and procurement.

Examples:

- Cement
- Steel
- Sand
- Blocks
- Tiles

A material may have:

- Category
- Unit
- Description
- Specification

---

## 10. Material Category

Represents the category to which a material belongs.

Examples:

- Cement
- Steel
- Electrical
- Plumbing
- Finishing

---

## 11. Supplier

Represents a construction material supplier participating in BuildPro.

A supplier may:

- Maintain a supplier profile.
- Provide different materials.
- Receive RFQs.
- Submit quotations.
- Receive Purchase Orders.
- Deliver materials.

---

## 12. Supplier Material

Represents a material offered by a specific supplier.

This entity connects:

Supplier
↔
Material

Supplier-specific information may include:

- Availability
- Supplier product code
- Brand
- Description

Final procurement prices are stored in quotations rather than relying only on catalog information.

---

## 13. Material Request

Represents a formal request created by a Site Engineer for materials required by a project.

A Material Request may be related to a project task.

Main information may include:

- Project
- Task
- Requested By
- Priority
- Required Date
- Status
- Notes

---

## 14. Material Request Item

Represents an individual material inside a Material Request.

Example:

Material Request MR-001:

- Cement — 500 Bags
- Steel — 3 Tons
- Blocks — 1,000 Pieces

Each material is stored as a separate Material Request Item.

---

## 15. Material Request Decision

Represents the Manager's decision regarding a submitted Material Request.

Possible decisions:

- Approved
- Rejected
- Modification Requested

The decision records:

- Decision
- Manager
- Date and Time
- Comment

---

## 16. RFQ

Represents a Request for Quotation created by the Procurement Officer.

An RFQ is created based on approved material requirements.

It may be sent to one or more suppliers.

---

## 17. RFQ Item

Represents an individual material requested inside an RFQ.

Each item contains information such as:

- Material
- Required Quantity
- Required Delivery Date
- Specifications

---

## 18. RFQ Supplier

Represents the relationship between an RFQ and a supplier invited to submit a quotation.

This allows one RFQ to be sent to multiple suppliers.

---

## 19. Quotation

Represents a commercial offer submitted by a supplier in response to an RFQ.

A quotation may contain:

- Supplier
- RFQ
- Submission Date
- Payment Terms
- Delivery Information
- Status

---

## 20. Quotation Item

Represents the supplier's offer for an individual RFQ item.

It may contain:

- Material
- Unit Price
- Available Quantity
- Delivery Time
- Notes

---

## 21. Purchase Order

Represents an official order issued to a selected supplier.

A Purchase Order is generated from an accepted supplier quotation.

One RFQ may result in multiple Purchase Orders when different suppliers are selected.

---

## 22. Purchase Order Item

Represents an individual purchased material inside a Purchase Order.

It may contain:

- Material
- Ordered Quantity
- Unit Price
- Total Amount

---

## 23. Delivery

Represents a shipment related to a Purchase Order.

A Purchase Order may have multiple deliveries.

Example:

Purchase Order:
500 Cement Bags

Delivery 1:
200 Bags

Delivery 2:
200 Bags

Delivery 3:
100 Bags

---

## 24. Delivery Item

Represents the quantity of a specific Purchase Order item included in a delivery.

This entity allows BuildPro to support partial deliveries.

---

## 25. Delivery Discrepancy

Represents a problem identified during site receiving.

Possible discrepancy types include:

- Short Quantity
- Damaged Material
- Incorrect Material
- Rejected Material
- Quality Issue

A discrepancy is linked to the relevant delivery and material.

---

## 26. Conversation

Represents a communication thread between BuildPro users.

A conversation may be associated with a business context such as:

- Project
- RFQ
- Purchase Order
- Delivery

---

## 27. Conversation Participant

Represents a user participating in a conversation.

A conversation may contain multiple participants.

---

## 28. Message

Represents an individual message sent inside a BuildPro conversation.

A message contains information such as:

- Sender
- Conversation
- Content
- Timestamp

---

## 29. Notification

Represents a system-generated notification for a user.

Examples:

- Material Request awaiting approval
- Material Request approved
- New RFQ received
- New quotation submitted
- Purchase Order created
- Delivery status changed
- Task updated

---

# Core Domain Relationships

The main BuildPro domain relationships can be summarized as:

```text
Organization
    |
    ├── Users
    |
    ├── Projects
    |
    └── Suppliers / Business Operations


Project
    |
    ├── Project Members
    |
    └── Tasks
          |
          └── Task Material Requirements
                    |
                    v
                 Material


Project / Task
      |
      v
Material Request
      |
      └── Material Request Items
              |
              v
      Material Request Decision
              |
              v
             RFQ
        /           \
 RFQ Items      RFQ Suppliers
        \           /
         Quotations
              |
       Quotation Items
              |
              v
       Purchase Order(s)
              |
       Purchase Order Items
              |
              v
          Delivery
              |
        Delivery Items
              |
              v
     Delivery Discrepancy