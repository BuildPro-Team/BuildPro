# Supplier Quotation contract

**Phase 0 · Proposed technical contract · Independent review pending**

[Issue #37](https://github.com/BuildPro-Team/BuildPro/issues/37) covers invited Supplier quotation submission and revision. Implementation owner is @alaa452. Independent reviewer is @Ahmad501-ai. Phase 0 delivers this contract and the independent QUO-05 Domain validation. The rest of the contract describes future work.

## Authority and dependencies

- [D02–D04 and D06](DECISIONS.md) govern cancellation, currency, state transitions and Supplier isolation. The [scope](../requirements/SCOPE_BASELINE.md) and [use cases](../analysis/USE_CASES.md#uc-38--submit-quotation) establish Supplier submission and buyer review. The [Domain model](DOMAIN_MODEL.md), [dictionary](DATA_DICTIONARY.md#20-quotation), [ERD](ERD.puml) and [QUO-01–09](DATABASE_RULES_AND_CONSTRAINTS.md#8-supplier-quotations-and-confidentiality) establish logical fields, line integrity and confidentiality.
- [Issue #36](https://github.com/BuildPro-Team/BuildPro/issues/36) owns RFQ state, issued line snapshots, invitation eligibility, deadlines and cancellation. The [RFQ API plan](../architecture/API_CONTRACT_PLAN.md#45-rfqs-item-sourcing-and-supplier-invitation-d02d04-d06) is the available proposal. No standalone reviewed RFQ contract or runtime was identified at the Phase 0 baseline, main `2a8d400`. RFQ allocation and approved demand stay upstream of #37.
- Use the [Supplier Catalog contract](SUPPLIER_CATALOG_CONTRACT.md) for Organization-to-Supplier identity. [Drafts #55](https://github.com/BuildPro-Team/BuildPro/pull/55), [#56](https://github.com/BuildPro-Team/BuildPro/pull/56) and [#57](https://github.com/BuildPro-Team/BuildPro/pull/57) carry its implementation. S33-05 is limited catalog discovery. Listing availability is informational and grants no RFQ or quotation access. [Issue #35 and Draft PR #58](https://github.com/BuildPro-Team/BuildPro/pull/58) feed approved demand to #36. #37 consumes issued RFQ lines independently of Material Request and approval internals.

## Logical model

Fields below follow the dictionary and ERD. Physical types, constraints and migration ownership still need review.

| Entity | Required fields | Nullable fields |
| --- | --- | --- |
| `Quotation` | `quotation_id` UUID PK, `rfq_id` UUID FK, `supplier_id` UUID FK, `status` workflow enum, `created_at` UTC timestamp | `payment_terms` text, `submitted_at` UTC timestamp |
| `QuotationItem` | `quotation_item_id` UUID PK, `quotation_id` UUID FK, `rfq_item_id` UUID FK, `offered_quantity` decimal, `unit_price` decimal | `estimated_delivery_days` integer |

- The quotation's RFQ and Supplier must match an invitation. At most one active Quotation is allowed per pair. Which states count as active remains open. A composite invitation FK is a physical proposal that depends on the #36 key and retention policy.
- Every line references a line on the same RFQ as its parent quotation. The pair `(quotation_id, rfq_item_id)` is unique. Omitted RFQ lines support partial offers. Submission requires at least one valid offered line. The offered quantity uses the issued RFQ item's unit.
- Offered quantity is positive, price is nonnegative, and an optional delivery estimate is nonnegative. Zero price and zero delivery days are permitted by QUO-05. [The Phase 0 Domain value](../../backend/src/BuildPro.Domain/Quotations/QuotationItemTerms.cs) enforces these sign rules for parsed decimals and preserves their values.
- Under D03, required ISO 4217 `RFQ.currency_code` is authoritative for every price. Procurement selects it before issue and issue freezes it. Reject an inconsistent currency and perform no FX. This resolves the older currency wording in the Domain model and the `unit_price` field description. A read DTO can derive `currencyCode` from the RFQ.
- UC-38 mentions optional notes. The logical model provides `payment_terms` and no separate notes field. Confirm whether notes are deferred or require an approved design change. Avoid treating payment terms as an implicit notes field.

## Access, lifecycle and history

| Operation | Approved boundary or current design requirement |
| --- | --- |
| Supplier reads invited RFQ | Require a valid session, current active user, Supplier role, active Supplier Organization and its resolved Supplier profile. Require that Supplier's explicit active invitation for the target RFQ. |
| Supplier opens own quotation | Require the matching active invitation and scope the quotation and its items by resolved Supplier ownership. Historical access after cancellation or invitation loss needs an explicit decision. Conceal the resource if the required grant is missing. |
| Supplier creates, edits or submits | Recheck current identity, role, Organization, resolved Supplier, active invitation, target ownership, RFQ response eligibility and deadline in the write transaction. Derive ownership, status and timestamps on the server. |
| Buyer reads offers | Eligible Procurement Officers and read-only Managers require buyer Organization and RFQ Project access. Site Engineer, unscoped buyer and Administrator-only roles have no ordinary quotation access. Buyer visibility before the deadline remains open. |

Scope filters precede search, counts, pagination and item lookups. Supplier projections exclude competitor identities, terms, counts and comparisons, along with buyer-internal Material Request sourcing. An invitation does not grant access to the buyer's Project directory. [Security policy §§4–5](../architecture/SECURITY_AND_AUTHORIZATION.md#5-resource-scoping-and-ownership-proof-chains).

The proposed first write slice permits creating and editing a draft and submitting it once within the eligible response window. Submission atomically persists validated terms and server UTC submission time. Submitted terms remain a stable snapshot under QUO-09, including after Catalog changes. UC-39 and the conditional alternative in UC-38 leave pre-deadline changes subject to policy. API-O03 leaves submitted revisions unresolved. Keep all submitted revision commands gated. Decide exact state codes and whether a reviewed revision would create a replacement offer, including how prior offers and active uniqueness are represented within the logical schema.

D02 allows controlled cancellation of a Draft or eligible unawarded Issued RFQ with no PO. Cancellation releases effective source allocations and invalidates unawarded offers while preserving their historical terms. #37 must reject quoting a canceled RFQ and exclude invalidated offers from eligible comparison or award. #36 owns the authoritative cancellation transaction. Agree how cancellation affects owner and buyer history visibility and how invalidation is represented before either module implements shared persistence.

## Proposed REST and concurrency

Adopt the supplier and buyer paths from [API plan §4.6](../architecture/API_CONTRACT_PLAN.md#46-supplier-quotations-comparison-and-award-d03-d04-d06). All paths below are under `/api/v1`.

| Method and path | Proposed contract |
| --- | --- |
| `GET /supplier/rfqs/{rfqId}/quotations` | Bounded scoped summaries for the current Supplier. |
| `POST /supplier/rfqs/{rfqId}/quotations` | Create draft with optional `paymentTerms`. Return `201`, representation and revision. Reconcile duplicate creation through an authorized read. |
| `GET /supplier/quotations/{quotationId}` | Own detail, lines and current revision. |
| `PATCH /supplier/quotations/{quotationId}` | Update draft `paymentTerms`. Omission preserves existing value and explicit null clears it. |
| `POST /supplier/quotations/{quotationId}/items` | Add a draft line with `rfqItemId`, `offeredQuantity`, `unitPrice` and optional `estimatedDeliveryDays`. |
| `PATCH /supplier/quotation-items/{quotationItemId}` | Edit only supplied line terms. The RFQ line identity stays fixed. |
| `DELETE /supplier/quotation-items/{quotationItemId}` | Remove an eligible draft line. No submitted-offer deletion or editing. |
| `POST /supplier/quotations/{quotationId}/submit` | Bodyless conditional command. Return the committed detail and new revision. |
| `GET /rfqs/{rfqId}/quotations`, `GET /quotations/{quotationId}` | Buyer summaries and detail within RFQ Project scope. Proposal limits buyer views to authorized submitted offers, with timing and historical states subject to review. |

Use explicit DTOs based on the logical fields. Detail includes derived `currencyCode`; item responses include the persisted quotation item ID. Prefer exact decimal strings for quantity and price on both clients, following the API-plan example. Reject unexpected writable fields such as price currency, Supplier identity, status and submission time. Keep exact JSON grammar, nullability details, pagination caps and response shapes under review with OpenAPI. Web uses same-origin cookie/CSRF. Flutter uses Auth-owned HTTPS bearer and secure storage. Commercial responses should use private no-store behavior. [ADR-007 HTTP contract](../architecture/AUTHENTICATION_SESSION_CONTRACT.md#6-http-and-client-contract).

Propose one opaque strong aggregate ETag covering the quotation header and its lines. Require one strong `If-Match` on existing-quotation mutations, with the parent tag for line operations. A changed line invalidates earlier header and submission revisions. Choose EF concurrency metadata, revision encoding and a common lock order with #36 before implementation. Recheck scope and resource eligibility under those guards so cancel, revocation, competing submissions and duplicate active creates cannot pass a stale check. On timeout or stale revision, reload and reconcile the current details. Require a deliberate retry of a write.

Apply authentication and Web CSRF before resource lookup. Propose `401` for absent or expired auth, `403` for role denial and opaque `404` for concealed or missing targets. Resolve scope before revealing deadline, state, revision or validation details. For visible eligible targets, use `428` for a missing precondition, `400` for malformed headers or DTOs, `412` for a stale revision, `422` for invalid line values or incompatible references, `409` for a state, deadline or uniqueness conflict, and `503` for storage outage. Confirm precedence where these overlap, particularly stale revision versus cancellation. Errors and logs should exclude commercial values and disclose no competing offer. [API conventions](../implementation/API_CONVENTIONS.md).

## Decisions for independent review

| Decision | Proposal or question |
| --- | --- |
| Lifecycle and revision | Review the exact states, actor transitions and active predicate. Confirm whether pre-deadline revision covers drafts only for initial delivery and how a later submitted revision would preserve audited terms. |
| Deadline and cancellation | Propose strict UTC `now < deadline`, checked using authoritative server time after acquiring write guards. Set clock precision and boundary semantics for a write that waits on locks. Confirm cancellation invalidation and the status, error and read behavior for retained offers. |
| Invitation and visibility | Define #36 invitation eligibility, withdrawal and expiry. Check whether commercial eligibility follows Catalog deactivation, which S33-02 only approves for catalog lifecycle. Specify historical owner access after invitation loss and buyer visibility before deadline. |
| Quantity, money and text | Select separate PostgreSQL precision and scale for quantity and unit price with #36 and downstream award/PO. Propose rejecting out-of-scale inputs before persistence and reviewing the rounding rule for derived monetary totals separately. Decide whether offered quantity may exceed requested quantity, payment-term normalization and limits, and the disposition of UC-38 notes. The Phase 0 Domain value imposes only QUO-05 sign rules. |
| Storage and concurrency | Agree on invitation and line integrity constraints, active-pair uniqueness, transaction lock order, ETag encoding and error precedence. Select a shared-file owner and migration order. |
| Wire contract | Review exact line DTOs, pagination, mutation success envelopes, error codes and reconciliation after ambiguous submit. Comparison, award, PO and notification integration have separate dependencies. |

## Acceptance and delivery

| Layer | Acceptance scenarios |
| --- | --- |
| Domain · Phase 0 | Positive fractional quantity and exact price survive unchanged, including fractions smaller than a currency minor unit. Zero quantity and negative price fail. Zero price, absent estimate and zero-day estimate pass. A negative estimate fails with its own parameter name. |
| Backend / PostgreSQL · after #36 | Include two invited Suppliers, an uninvited Supplier, inactive or revoked actors, an unrelated buyer and eligible buyer roles. Verify opaque access across list/count/detail/item reads and writes. Verify partial valid submission, empty/duplicate/foreign lines, owner spoofing, currency mismatch and the instant before, at and after deadline. Race duplicate create, stale line change versus submit, cancel versus submit and revocation versus submit. Verify one authoritative winner where required, rollback without partial terms, preserved submitted history and fresh/upgrade EF parity on an owned disposable database. |
| React and Flutter · after reviewed API | Invited Supplier reviews RFQ terms, edits a partial draft and submits with the issued currency visible. Test exact decimal entry, keyboard or assistive labels, empty/loading/error/denied states, input retention on validation, reload and explicit stale retry, logout/route cancellation and revocation with no stale commercial data. Authorized buyer sees a read-only projection and competitor content is absent from Supplier responses. Exercise Web cookies/CSRF and Android bearer over trusted HTTPS. |

After #36 publishes its reviewed RFQ and invitation contract, resolve the affected decisions above and agree on persisted lineage and lock ordering. Then implement a scoped read and its cross-Supplier tests against the real RFQ model before adding draft and submission writes. Phase 0 is independently reversible as a three-file code and documentation change.
