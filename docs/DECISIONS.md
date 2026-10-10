# BuildPro Design Decisions

## D-01 Material Request Approval
Every Material Request must be approved by the Project / Company Manager before it can proceed to procurement.

## D-02 Supplier Selection
The Procurement Officer is responsible for selecting the supplier after reviewing and comparing submitted quotations.

## D-03 Supplier Selection Approval
Supplier selection does not require additional approval from the Project / Company Manager.

## D-04 Multiple Purchase Orders per RFQ
A single RFQ may generate multiple Purchase Orders when materials are awarded to different suppliers.

## D-05 Multiple Deliveries per Purchase Order
A Purchase Order may be fulfilled through multiple partial deliveries until the ordered quantities are fully received.

## D-06 Multiple Roles per User
A user may be assigned more than one role within BuildPro, depending on their responsibilities in the company or project.i

## RFQ Project Scope

- Each RFQ belongs to exactly one Project.
- One RFQ may include multiple approved Material Requests.
- All Material Requests included in an RFQ must belong to the same Project.
- One Material Request may contribute to multiple RFQs.
- The system must preserve item-level quantity traceability.
- An RFQ may be sent to one or multiple Suppliers.
- One RFQ may generate multiple Purchase Orders.