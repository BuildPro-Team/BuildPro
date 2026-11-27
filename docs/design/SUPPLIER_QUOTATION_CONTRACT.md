# Supplier Quotation contract

The Supplier Quotation MVP covers an invited supplier’s partial offer from draft through submission and authorized buyer review. The requester confirmed the three policy choices on 2026-11-27. Independent review remains a separate gate. [Issue #37](https://github.com/BuildPro-Team/BuildPro/issues/37) · [RFQ MVP](../implementation/RFQ_MVP.md) · [D02–D04 and D06](DECISIONS.md) · [Data Dictionary](DATA_DICTIONARY.md#20-quotation)

## Confirmed policies

| Decision | Approved MVP behavior |
| --- | --- |
| Lifecycle | One quotation per RFQ and Supplier. An editable `DRAFT` becomes immutable `SUBMITTED` with a server UTC timestamp. Create, edit and submit require strict server UTC `now < deadline` after write locks. Submission requires at least one offered line. Revisions of submitted offers are deferred. |
| Visibility | Current Procurement Officers who are Project members and current Managers in the owning active buyer organization can read submitted offers immediately. Active Supplier users see only their own offer while the Supplier profile and invitation are active, including after the deadline. Loss of invitation or RFQ cancellation conceals the offer from Suppliers. Buyers retain submitted offers as history after cancellation. |
| Draft fields | One atomic save includes optional payment terms (up to 2,000 characters) and a subset of issued RFQ lines. An offered quantity is positive and at most the requested quantity, with up to 15 whole and three fractional digits. A unit price is nonnegative with up to 15 whole and four fractional digits. Delivery days are optional nonnegative integers. The supplied currency must match the issued RFQ. Separate notes are deferred. |

The approved model uses the existing seven `Quotation` and six `QuotationItem` fields. The RFQ and Supplier pair references the invitation’s composite key and is unique. Each RFQ item appears at most once in a quotation. The application checks that quoted RFQ items belong to the quotation’s RFQ while holding the RFQ lock. Currency is derived from the issued RFQ. Reuse the [QUO-05 Domain value](../../backend/src/BuildPro.Domain/Quotations/QuotationItemTerms.cs) to enforce sign rules.

## REST contract

All paths use `/api/v1`. Supplier routes verify current Supplier organization, profile, invitation and ownership. Buyer routes verify current role and buyer scope, and select only submitted offers. Supplier responses exclude competitor identities, terms, counts and buyer-internal provenance.

| Method and path | Result |
| --- | --- |
| `GET /supplier/rfqs/{rfqId}/quotations` | The invited RFQ’s terms and lines, the caller’s quotation ID when present, and draft creation availability. |
| `POST /supplier/rfqs/{rfqId}/quotations` | Create the caller’s draft from a complete draft payload. Return `201`, a Location and an ETag. |
| `GET /supplier/quotations/{quotationId}` | Return own terms, offered lines and available actions, with an ETag. |
| `PUT /supplier/quotations/{quotationId}` | Replace the draft terms and line selections with `If-Match`. Return `200` and the new revision. |
| `POST /supplier/quotations/{quotationId}/submit` | Submit with an empty body and `If-Match`. Return `200` and the committed representation with ETag. |
| `GET /rfqs/{rfqId}/quotations` | Paged submitted offers within buyer scope. Include RFQ state and identify the Supplier to authorized buyers. |
| `GET /quotations/{quotationId}` | Read one submitted offer, including commercial terms, Supplier name and RFQ state. |

A complete draft accepts `currencyCode`, nullable `paymentTerms`, and `items`. Each item accepts `rfqItemId`, exact decimal strings `offeredQuantity` and `unitPrice`, and nullable `estimatedDeliveryDays`. The server derives identities, status and timestamps. An empty draft can be saved. Optional text is trimmed and whitespace-only text clears the terms. The API rejects malformed or unknown fields and any out-of-scale quantity or price. Buyer pagination defaults to 25 and permits up to 100 rows per page.

Responses use `Cache-Control: no-store`. Web uses same-origin HTTPS cookie and CSRF. Flutter uses the Auth-owned HTTPS bearer and secure storage. A missing or concealed resource returns `404`, an ineligible role returns `403`, and absent authentication returns `401`. Scope is checked before exposing current state, deadline or revision. Authorized writes can return `428` for missing `If-Match`, `400` for malformed inputs or headers, `412` for a stale revision, `422` for invalid terms, and `409` for a closed deadline, duplicate draft or immutable submission. Clients reload and offer deliberate retry in an uncertain or stale state.

## Integration and verification plan

- Preserve both heads of [PR #59](https://github.com/BuildPro-Team/BuildPro/pull/59) and [PR #61](https://github.com/BuildPro-Team/BuildPro/pull/61) in the quotation branch history. The Quotation migration follows `AddRfqs`. Refuse schema rollback while quotations remain. Keep the RFQ branch unchanged and retarget the existing Draft PR #59 to `feature/36-rfq-mvp`.
- Use an RFQ row lock shared with RFQ cancellation inside `READ COMMITTED`. Start from a scoped invitation and recheck current identity, profile, invitation, RFQ state and deadline after acquiring the lock and supplier authorization guards. Submitted terms survive RFQ cancellation. A future comparison or award must use only submitted offers on issued RFQs with eligible invitations. Comparison and award are outside this implementation.
- Implement PostgreSQL constraints and approved HTTP contracts, then surface links from RFQ details and reuse the existing client transports and guarded screens. Verify open and denied paths, exact quantity and price, deadline, stale writes, cancel versus submit, quote retention, migration apply/upgrade/parity, and client paths on isolated infrastructure. Record checks and limitations in the Draft PR.
