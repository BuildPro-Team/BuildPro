# RFQ MVP

Procurement can draft an RFQ from one Project’s approved Material Requests, select suppliers and issue or cancel it. Suppliers can read terms and material lines for their active invitations. This feature implements [Issue #36](https://github.com/BuildPro-Team/BuildPro/issues/36) on the [PR #60 integration baseline](https://github.com/BuildPro-Team/BuildPro/pull/60).

## Contract

The requester approved the transition codes, draft save and authorization matrix on 2026-11-27. The [approved plan](../ai/plans/36-rfq-mvp.md#confirmed-product-choices) records the decisions and the [REST routes](../ai/plans/36-rfq-mvp.md#rest-and-client-contract). The [Data Dictionary](../design/DATA_DICTIONARY.md#16-rfq) and [D01–D06](../design/DECISIONS.md) define the underlying relationships.

- The draft title supports 1–160 Unicode scalar values. The deadline must carry an explicit UTC offset. The API returns UTC timestamps at PostgreSQL microsecond precision. The currency must be an uppercase ISO 4217 List One code with numeric minor units, using the SIX snapshot published 2026-09-17. [SIX ISO 4217 maintenance list](https://www.six-group.com/en/products-services/financial-information/market-reference-data/data-standards.html)
- The full draft accepts up to 200 unique `sources` and 100 unique `supplierIds`. A source has `materialRequestItemId` and `allocatedQuantity`. Quantities use positive decimal strings with up to 15 whole digits and three fractional digits. The API derives exact line totals and matching material, unit, specification and delivery date from approved demand. Draft quantities may overlap other RFQs until issuance. The source selector returns approved and currently available quantities.
- Buyer lists return `data`, `page` and `canCreate`. Buyer details also return `items`, `sources`, `suppliers` and action capabilities. Supplier details return the RFQ ID, title, currency, state, response deadline and materials. Pagination uses `page` and `pageSize`, with a default of 25 and a maximum of 100 per page.
- Draft replacement, issue and cancel require one quoted, strong `If-Match`. An RFQ write returns the aggregate and a new ETag. Issue and cancel have empty request bodies. A stale revision returns `412`. Current-state conflicts return a specific `409` code, including `RFQ_ALLOCATION_CONFLICT`, `RFQ_DEADLINE_PASSED`, `RFQ_INCOMPLETE` and `RFQ_SUPPLIER_INACTIVE`.
- Procurement and Managers reach RFQs through Projects. Supplier accounts use **RFQ Invitations**. Both clients use the existing authentication owners for HTTPS, cancellation and session cleanup. Web writes use cookie/CSRF. Flutter requests use the Auth-owned bearer transport and Android secure storage integration.

## Transaction and audit behavior

An RFQ write locks the buyer organization and user, then the Project. Existing RFQ changes next lock the RFQ row and read its current aggregate revision. Issuance and cancellation of an issued RFQ take the same approved Material Request Item locks in ascending order. The transaction uses `READ COMMITTED` so the effective allocation query sees transactions committed while waiting for those locks. The only effective allocations belong to `ISSUED` RFQs.

Creating a draft records the creator and UTC creation time. Issuing activates invitations and records their issue time. Cancelling revokes invitations and preserves those rows and every source row. This gives the buyer traceability for selected suppliers and demand. The schema contains the four ERD entities and uses restrictive foreign keys. The additive migration follows Material Request decisions and refuses rollback when RFQ history exists.

Issue #37 and future PO persistence must serialize eligibility and award against the same RFQ row lock. Quotation eligibility must exclude cancelled RFQs. The PO integration must check for any PO within the RFQ cancellation transaction before releasing demand under D02. This integration baseline contains only the RFQ side of that contract.

## Defense questions

1. **Where is the link to an approved request stored?** An RFQ item links to each contributing Material Request Item through `RFQItemSource`. Joining through the source line identifies its Material Request and Project.
2. **How do competing RFQs avoid double allocation?** They acquire the same demand-row locks, read effective totals after locking, and update the RFQ state and invitations in one transaction.
3. **What survives cancellation?** The buyer keeps the RFQ, items, source quantities and revoked invitations. The cancelled RFQ no longer consumes approved demand.
4. **Who can issue an RFQ, and who can read it?** A current Procurement Officer who belongs to the owning active buyer organization and Project can issue on an active Project. Owning-organization Managers have read access. Suppliers need an active profile and their own issued invitation.
5. **How do both clients handle stale drafts?** Each sends the last ETag with the write. The server returns `412` for a stale version, and the client provides a reload and deliberate retry.

## Verification

Verification results and remaining review gates are tracked in the [delivery plan](../ai/plans/36-rfq-mvp.md#progress).
