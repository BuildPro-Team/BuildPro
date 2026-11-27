# BuildPro — API Contract Plan

## 1. Purpose and boundaries

Define one coherent, versionable **REST/JSON** contract for both the responsive Web Application and the Mobile Application. The backend enforces business invariants, identity, organization/project scope, object-level supplier restrictions and named status transitions. Clients do not access tables or decide whether an action is authorized.

**In scope:** API resource families, candidate routes, request/response DTO conventions, action and authorization expectations, pagination/filtering, safe errors, concurrency/retry requirements, representative payloads, cross-client consistency and testing/traceability.

**Status update 2026-10-24:** ADR-007 authentication routes/DTOs, transport, expiry, revocation and technical storage are now defined by the accepted [session contract](AUTHENTICATION_SESSION_CONTRACT.md). They are NOT IMPLEMENTED. Other business routes/conventions in this document remain proposals; exact business schemas/enums/idempotency/cloud and exceptional workflows remain unresolved.

## 2. Contract conventions — proposal for approval

| Concern | Proposed contract convention | Decision status |
|---|---|---|
| Base path | `/api/v1`; use URI path parameters such as `{projectId}` | Proposed; confirm before publishing OpenAPI |
| Transport | HTTPS in hosted/shared environments; local development transport exceptions documented explicitly | Proposed |
| Representation | JSON, `Content-Type: application/json`; UTF-8; camelCase names in DTOs | Proposed |
| Resource identifiers | UUID strings as in Step 3 logical model; IDs issued by backend | Source-aligned logical IDs; encoding convention proposed |
| Date/time | ISO 8601 UTC instants (`2026-10-10T12:00:00Z`); calendar dates as `YYYY-MM-DD` | Based on Data Dictionary UTC/date convention |
| Quantities and money | Fixed-precision **decimal strings**, e.g. `"12.500"`, `"99.95"`; never floating-point for authoritative calculations | Transport representation proposed; scale/rounding still open |
| Currency | `currencyCode` ISO 4217 on RFQ and relevant views; quote/PO currency **derived from RFQ** | D03 approved; serialization proposed |
| List results | Filter first by organization/project/resource permissions, then paginate | Required security behavior; shape proposed |
| API responses | Resource-specific DTO; no raw ORM/entity serialization or sensitive `passwordHash` | Proposed implementation pattern |
| Status updates | Named command endpoints, **not** arbitrary `PATCH {"status": ...}` | D04 approved principle |
| Requests | Reject unknown/forbidden writable fields or normalize under a documented strict schema; server owns actor, tenant and timestamps | Proposed boundary rule |
| API documentation | One OpenAPI 3.x contract shared by Web and Mobile after review | Step 4 baseline direction |

### 2.1 JSON response shapes (examples, not locked DTOs)

**Single-resource success:** return the authorized resource object directly (`200`), or the new resource (`201`) with a `Location` header. A no-body command may return `204`; a command requiring updated state can return the updated resource (`200`). Pick one convention per endpoint in OpenAPI; **do not treat this draft as a completed response-by-response schema**.

**Paginated list, proposed:**

```json
{
  "data": [{ "projectId": "11111111-1111-4111-8111-111111111111", "name": "North Site" }],
  "page": { "limit": 25, "nextCursor": null, "hasMore": false }
}
```

Use opaque cursors for changing message, notification and transaction feeds. The team may select offset pagination for stable administrative catalogs; mixed styles must be documented, not improvised per controller. **No total count or search facet may reveal unauthorized records.** Default/max page sizes and cursor encoding remain open.

### 2.2 Request/response model rules

1. **Create DTOs** accept only fields the caller is permitted to choose. Backend resolves `createdByUserId`, `requestedByUserId`, organization identity, `receivedByUserId`, `submittedAt`, etc. from authoritative context.
2. **Read DTOs** include calculated display information only when permitted. Avoid embedding full Project objects in supplier-facing RFQs and avoid any competing supplier data in supplier DTOs.
3. **Commercial totals** are calculated in the backend from fixed-precision prices/quantities. Return currency alongside priced aggregates; never perform implicit FX conversion.
4. **Identifiers in URLs** are selectors, not authorization grants. Every detail lookup, nested list, aggregate, download and command re-checks tenant/project/supplier access.
5. **Line arrays** use entity-correct source IDs and positive quantities. Reject cross-RFQ, cross-Quotation, cross-PO and cross-Project references.
6. **Separate request projections by actor:** procurement may see a complete buyer-side RFQ; supplier sees only invited RFQ content needed for bidding, **not** originating buyer request documents or other suppliers' offers.

## 3. Authentication and identity boundary

ADR-007 selects PostgreSQL opaque sessions by explicit approval on 2026-10-24. The following is the accepted design for Issue #11, **not current executable routes**. Exact requests/responses, errors, secret handling, Web/Mobile transport and concurrency are authoritative in the [session contract](AUTHENTICATION_SESSION_CONTRACT.md#6-http-and-client-contract).

| Method | Accepted route (not implemented) | Purpose | Guard / special note |
|---|---|---|---|
| `GET` | `/api/v1/auth/csrf` | Web antiforgery bootstrap | Anonymous/current identity; no renewal; no-store |
| `POST` | `/api/v1/auth/login` | Web login; sets HttpOnly session cookie | JSON + antiforgery; shared login limits; current eligibility |
| `POST` | `/api/v1/auth/mobile/login` | Mobile login; returns opaque bearer secret once | JSON credentials; no cookie fallback; shared login limits |
| `POST` | `/api/v1/auth/logout` | Revoke presented session; clear Web cookie | 204 when ended; cookie mode requires antiforgery; store failure 503 |
| `GET` | `/api/v1/me` | Current user, active organization and effective roles | Authenticated, status-checked; no secret fields |

**Transport:** Web host-only Secure/HttpOnly cookie; Mobile `Authorization: Bearer <opaque-session-token>`, not JWT claims. Reject mixed/mismatched carriers. Current roles/organization and resource permission are checked server-side; a session never grants broad Project or other-tenant access. `/me/permissions` remains deferred; `/me` is non-renewing. No `/refresh` endpoint.

**Do not design public registration, password-reset email flows, MFA endpoints, or persistent refresh-token storage here:** none of those workflows is fully specified by the supplied documents. Add them only after deciding account provisioning and security UX.

## 4. Endpoint catalog — proposed routes (not implemented)

**Legend:** `M` Manager; `E` Site Engineer; `P` Procurement Officer; `S` Supplier; `A` System Administrator. Role labels below are **coarse capability hints only**, always ANDed with resource authorization. `R` = authorized read; `W` = authorized write; `—` = not a new route in MVP. Path hierarchy does **not** by itself grant access.

### 4.1 Identity, organization and platform administration

| Method | Proposed endpoint | Purpose / authorization |
|---|---|---|
| `GET` | `/api/v1/organizations/{organizationId}` | Authorized own-organization administrative summary; not a tenant-directory endpoint |
| `GET` | `/api/v1/admin/organizations` | A: list/manage organization accounts per approved platform scope |
| `POST` | `/api/v1/admin/organizations` | A: create a tenant account; provisioning validation TBD |
| `PATCH` | `/api/v1/admin/organizations/{organizationId}` | A: limited account status/details changes; not commercial record edits |
| `GET` | `/api/v1/admin/users` | A: authorized platform user/account monitoring; restrict exposed personal fields |
| `POST` | `/api/v1/admin/users` | A: provision user account; password delivery method TBD |
| `PATCH` | `/api/v1/admin/users/{userId}` | A: account details/activate/deactivate; no procurement privilege |
| `PUT` | `/api/v1/admin/users/{userId}/roles` | A: replace role assignments with audited/validated roles; cross-tenant role rules TBD |
| `GET` | `/api/v1/admin/settings` | A: permitted system settings, after definition of settings schema |
| `PATCH` | `/api/v1/admin/settings` | A: only settings in approved allowlist, not a generic key/value escalation mechanism |
| `GET` | `/api/v1/admin/health-summary` | A: operational counters/health, not business quotation content |
| `GET` | `/api/v1/admin/logs` | A: sanitized operational logs; retention/storage and sensitive-data policy TBD |

**Design constraint:** `System Administrator` role does **not** automatically authorize fetching tenant material requests, project messages or confidential quotations. Broad tenant-data visibility and impersonation require a separate approved security policy. Settings/log endpoint feasibility depends on operational data sources, not a silent 31st business entity.

### 4.2 Projects, membership, tasks and task materials

**Project update 2026-10-27:** the nine Project/membership operations, DTOs, errors and preconditions are requester-approved in the [Project API contract](PROJECT_MANAGEMENT_API_CONTRACT.md). That contract supersedes the Project-only proposal rows below. Project Management is implemented. Task routes remain unimplemented proposals governed by the product-approved, technically pending [Task contract](../design/TASK_MANAGEMENT_CONTRACT.md).

| Method | Proposed endpoint | Purpose / authorization |
|---|---|---|
| `GET`, `POST` | `/api/v1/projects` | List scoped Projects for authorized buyer roles / M creates own-organization Project |
| `GET`, `PATCH` | `/api/v1/projects/{projectId}` | Buyer members view / M manages; supplier **not** granted Project read by RFQ invitation |
| `GET`, `POST` | `/api/v1/projects/{projectId}/members` | M manages buyer-side ProjectMember assignments |
| `DELETE` | `/api/v1/projects/{projectId}/members/{userId}` | M removes authorized member, subject to project policy |
| `GET`, `POST` | `/api/v1/projects/{projectId}/tasks` | Project-scoped task list / M creates task |
| `GET`, `PATCH` | `/api/v1/tasks/{taskId}` | M manages; assigned E may update permitted fields (not general task ownership/assignment) |
| `GET`, `POST` | `/api/v1/tasks/{taskId}/material-requirements` | Authorized Project members view; M or assigned E creates for a mutable Task; server derives unit |
| `PATCH` | `/api/v1/task-material-requirements/{requirementId}` | M or assigned E changes `requiredQuantity` only, with the requirement ETag |

**Task decision update 2026-11-15:** TM-01 through TM-18 are product-owner approved, but independent technical review and #31/#32 remain implementation gates. Requirement `materialId` and derived `unit` are immutable; DELETE and Material replacement are excluded from the MVP. See the [Task contract](../design/TASK_MANAGEMENT_CONTRACT.md) for the exact operation matrix, ETags, errors and historical Material-reference policy.

### 4.3 Materials and supplier catalog

**Supplier Catalog branch implementation.** [Issue #33](https://github.com/BuildPro-Team/BuildPro/issues/33) records S33-01 through S33-07 product approval on 2026-11-18, limited S33-05 pre-RFQ discovery and the S33-06 deferral of profile and listing DELETE. All twelve Supplier operations are implemented in unmerged [Draft PR #55](https://github.com/BuildPro-Team/BuildPro/pull/55). The [REST contract](../design/SUPPLIER_CATALOG_CONTRACT.md#6-rest-implementation--technical-review-pending) lists each operation, DTO, status, ETag and validation rule. Existing global Catalog permissions follow [SEC-08](SECURITY_AND_AUTHORIZATION.md#431-sec-08--global-shared-material-catalog).

| Method | Endpoint | Purpose / authorization |
|---|---|---|
| `GET` | `/api/v1/material-categories` | Authorized material classification lookup |
| `POST`, `PATCH` | `/api/v1/material-categories`, `/api/v1/material-categories/{categoryId}` | Procurement Officer only under existing SEC-08 |
| `GET`, `POST` | `/api/v1/materials` | Shared material lookup / P manages material definitions |
| `GET`, `PATCH` | `/api/v1/materials/{materialId}` | Scoped read / authorized catalog modification |
| `GET` | `/api/v1/suppliers` | P in an active Construction Company. Scoped directory of active Suppliers in active Supplier organizations. |
| `GET` | `/api/v1/suppliers/{supplierId}` | Same P scope. Limited BuyerSupplier projection. |
| `GET` | `/api/v1/suppliers/{supplierId}/materials` | Same P scope. Limited BuyerListing projection and scoped pagination. |
| `GET`, `POST`, `PATCH` | `/api/v1/suppliers/me` | Eligible S. Own profile read, single bootstrap and conditional display-name update. |
| `POST` | `/api/v1/suppliers/me/activate`, `/api/v1/suppliers/me/deactivate` | Eligible S. Own profile lifecycle commands using `expectedSupplierRevision`. |
| `GET`, `POST` | `/api/v1/suppliers/me/materials` | Eligible S. Own listing list and create. Create requires an active profile. |
| `GET`, `PATCH` | `/api/v1/suppliers/me/materials/{supplierMaterialId}` | Eligible S. Own listing detail and conditional metadata update. PATCH requires an active profile. |

S33-05 is limited to these buyer GETs. D06 governs procurement and Project resources. PATCH requires the quoted strong `If-Match` for the same target; lifecycle commands carry the unquoted parent revision as `expectedSupplierRevision`. DELETE remains outside the Supplier MVP. See the [delivery record](../implementation/SUPPLIER_CATALOG_DELIVERY.md) for locally verified behavior and pending independent review, including F55-02.

### 4.4 Material Requests and Manager approval (D01, D04)

**Product decision update 2026-11-15:** MR-D01 through MR-D07 are approved by the project owner in the [Material Requests contract](../design/MATERIAL_REQUEST_CONTRACT.md), but independent technical/security/database review is pending. **Branch status (2026-11-19):** the five #34 route groups below (list/create, detail/header PATCH, item add, item PATCH/DELETE, submit) are implemented on `feature/34-material-requests` with PROPOSED technical decisions recorded in contract §11. They are **NOT APPROVED** and must not merge before independent sign-off. The `pending-approval` and `decisions` routes remain proposed and are owned by #35. The contract supersedes conflicting examples: quantity is an exact decimal string, item unit is server-derived, one material per request, only the originating eligible Site Engineer edits/resubmits, and strong `If-Match` protects mutations. Manager decisions and append-only decision history are owned by Issue #35; task linkage is optional and cannot be implemented against a missing Task FK.

| Method | Proposed endpoint | Purpose / authorization |
|---|---|---|
| `GET`, `POST` | `/api/v1/projects/{projectId}/material-requests` | M/E/P scoped list; E creates *draft* MR for assigned Project |
| `GET`, `PATCH` | `/api/v1/material-requests/{requestId}` | Allowed buyer views; E edits **only eligible draft/modification-requested fields** |
| `POST` | `/api/v1/material-requests/{requestId}/items` | E adds line while request is editable |
| `PATCH`, `DELETE` | `/api/v1/material-request-items/{itemId}` | E updates/removes line only while request is editable |
| `POST` | `/api/v1/material-requests/{requestId}/submit` | E: guarded submission for Manager review; minimum one valid line |
| `GET` | `/api/v1/material-requests/pending-approval` | M: tenant/project-scoped approval queue; must not leak other organizations' records |
| `GET` | `/api/v1/material-requests/{requestId}/decisions` | Authorized buyer-side decision history; server-generated actor/time |
| `POST` | `/api/v1/material-requests/{requestId}/approve` | M: append decision + transition atomically; **freeze approved content** |
| `POST` | `/api/v1/material-requests/{requestId}/reject` | M: append rejection decision, guarded transition |
| `POST` | `/api/v1/material-requests/{requestId}/request-modification` | M: append decision; only later eligible revision/resubmission allowed |

**Never:** `PATCH /material-requests/{id}` after approved state, delete approved MR lines, or accept `approvedByUserId` from the browser. New demand must use a **new** MR after approval. Exact status labels remain subject to D04 finalization.

### 4.5 RFQs, item sourcing and supplier invitation (D02–D04, D06)

| Method | Proposed endpoint | Purpose / authorization |
|---|---|---|
| `GET`, `POST` | `/api/v1/projects/{projectId}/rfqs` | M read / P list-create buyer-scoped RFQs; creation includes required single `currencyCode` |
| `GET`, `PATCH` | `/api/v1/rfqs/{rfqId}` | M/P view buyer-side; P edits only authorized **draft** fields |
| `GET`, `POST` | `/api/v1/rfqs/{rfqId}/items` | P: draft RFQ lines, source quantities/compatible material checks |
| `PATCH`, `DELETE` | `/api/v1/rfq-items/{rfqItemId}` | P: draft-only line editing; no silent issued-item amendment |
| `PUT` | `/api/v1/rfq-items/{rfqItemId}/sources` | P: replace **draft** source allocations (`materialRequestItemId`, `allocatedQuantity`) |
| `GET`, `POST` | `/api/v1/rfqs/{rfqId}/invitations` | P buyer-side invitation selection/list for draft RFQ |
| `DELETE` | `/api/v1/rfqs/{rfqId}/invitations/{supplierId}` | P: remove **draft** invitation; issued invitation changes need separate policy |
| `POST` | `/api/v1/rfqs/{rfqId}/issue` | P: validate source reconciliation + project + suppliers + future deadline + currency, claim allocations atomically |
| `POST` | `/api/v1/rfqs/{rfqId}/cancel` | P: controlled cancel (Draft or eligible unawarded Issued); **blocked if any PO exists** |
| `GET` | `/api/v1/supplier/rfqs` | S: list only **explicitly invited** RFQs for its supplier organization |
| `GET` | `/api/v1/supplier/rfqs/{rfqId}` | S: supplier-safe RFQ projection; no buyer MR provenance or competitor identities/offers |

**Sourcing rule:** On issue, every RFQ source must trace through `RFQItemSource → MaterialRequestItem → MaterialRequest` to an **approved request of the same `RFQ.project_id`**; sources sum to each RFQ item requested quantity. Draft sources do not reserve demand. Successful issue atomically makes the allocations effective, with concurrency protection. A canceled eligible RFQ keeps historical sources but releases effective allocations, **not** by deleting source rows. Invitation grants access only to the invited RFQ, not to general buyer Projects.

**No** `/rfq-material-requests` header junction endpoint, and no automatic FX conversion.

### 4.6 Supplier quotations, comparison and award (D03, D04, D06)

| Method | Proposed endpoint | Purpose / authorization |
|---|---|---|
| `GET`, `POST` | `/api/v1/supplier/rfqs/{rfqId}/quotations` | S: own quote(s), create eligible draft for an active invitation; at most one active quote per RFQ/Supplier |
| `GET`, `PATCH` | `/api/v1/supplier/quotations/{quotationId}` | S: read/edit own **draft** quotation only within valid period |
| `POST` | `/api/v1/supplier/quotations/{quotationId}/items` | S: draft-only quoted lines, priced in RFQ currency |
| `PATCH`, `DELETE` | `/api/v1/supplier/quotation-items/{quotationItemId}` | S: own draft line changes only |
| `POST` | `/api/v1/supplier/quotations/{quotationId}/submit` | S: guarded submission before deadline; complete valid priced items |
| `GET` | `/api/v1/rfqs/{rfqId}/quotations` | P and M read authorized buyer-side offers; not accessible to suppliers |
| `GET` | `/api/v1/quotations/{quotationId}` | P/M read authorized quotation with original RFQ/project scope |
| `GET` | `/api/v1/rfqs/{rfqId}/quotation-comparison` | P and M read permitted comparison view: currency, quantity, price, delivery days, payment terms |

**Supplier selection is a business use case, not a new `Award` entity.** Under the current 30-entity ERD, any durable line-level selection must be **represented by resulting supplier-specific PurchaseOrder and PurchaseOrderItem records** or receive explicit Step 3 approval for a new design. Do not promise a persistent `/awards` resource with no source model. Procurement has selection authority **without an additional Manager approval**.

**Post-submission quotation edits:** UC-39 says edits are possible before the deadline, but Step 3 flags quotation revisions/amendments as unresolved. This draft permits editing **draft** offers and does **not** authorize mutation of a submitted quotation. A separately approved design is required to implement editing/re-submitting submitted commercial snapshots.

### 4.7 Purchase Orders (D03, D04, D06)

| Method | Proposed endpoint | Purpose / authorization |
|---|---|---|
| `GET` | `/api/v1/purchase-orders` | M/E/P permitted buyer view limited by Project and role; S **cannot** use buyer directory |
| `POST` | `/api/v1/purchase-orders` | P: select eligible submitted quotation and requested quote lines to create **one supplier-specific PO**; final issue policy TBD |
| `GET` | `/api/v1/purchase-orders/{purchaseOrderId}` | P/M and authorized E read buyer view; S receives only its own PO via supplier namespace |
| `POST` | `/api/v1/purchase-orders/{purchaseOrderId}/issue` | P: guarded PO issuance from eligible quote; no second Manager approval |
| `GET` | `/api/v1/supplier/purchase-orders` | S: only POs with `supplier_id` belonging to current supplier organization |
| `GET` | `/api/v1/supplier/purchase-orders/{purchaseOrderId}` | S: only own awarded PO and needed PO lines |

A PO must have exactly one Supplier; its Quotation and RFQ must match. POItem quantities cannot exceed eligible offered/previously ordered totals. Money is recorded under parent RFQ `currencyCode` and final unit prices snapshot at issue. **PO cancellation, post-issue commercial amendment, payments and refund endpoints are not authorized by existing decisions.**

### 4.8 Shipments, receiving and discrepancies (D05, D06)

| Method | Proposed endpoint | Purpose / authorization |
|---|---|---|
| `GET` | `/api/v1/deliveries` | M/E/P role- and Project-scoped delivery list |
| `GET` | `/api/v1/deliveries/{deliveryId}` | M/E/P scoped buyer read; no general supplier access to this buyer endpoint |
| `GET`, `POST` | `/api/v1/supplier/purchase-orders/{purchaseOrderId}/deliveries` | S: view/create shipment(s) only for own PO; validation of PO item ownership |
| `GET` | `/api/v1/supplier/deliveries/{deliveryId}` | S: details only for shipments from own PO |
| `POST` | `/api/v1/supplier/deliveries/{deliveryId}/dispatch` | S: guarded shipping command; exact transition names still TBD |
| `POST` | `/api/v1/supplier/deliveries/{deliveryId}/mark-arrived` | S: proposed logistics status command; confirm who can attest physical arrival |
| `POST` | `/api/v1/delivery-items/{deliveryItemId}/confirm-receipt` | **E** on matching Project: one atomic, immutable receiving snapshot per DeliveryItem |
| `GET` | `/api/v1/delivery-items/{deliveryItemId}/discrepancies` | Authorized buyer roles; supplier read only through explicit own-PO projection if approved |
| `POST` | `/api/v1/delivery-items/{deliveryItemId}/discrepancies` | E: record shortage/damage/incorrect/rejection or quality issue, with affected quantity |

A supplier **never** confirms site receipt. A confirmation stores `receivedQuantity`, `acceptedQuantity`, `receivedByUserId`, `receivedAt` together under transactional concurrency control. Enforce `0 ≤ acceptedQuantity ≤ receivedQuantity`; preserve **ordered vs shipped vs received vs accepted** quantities independently. The same DeliveryItem cannot be confirmed twice; further partial shipments create new Deliveries/DeliveryItems. In the MVP there is no generic PATCH endpoint for overwriting confirmed receipts.

**Attachment handling:** Step 3 has `DeliveryDiscrepancy.attachment_url`, but file upload protocol, malware/size policy and local/private storage are not selected. A future attachment endpoint must issue an access-checked reference and **must not** expose public sensitive files. No storage provider assumed here.

### 4.9 Conversations, messages and in-app notifications

| Method | Proposed endpoint | Purpose / authorization |
|---|---|---|
| `GET`, `POST` | `/api/v1/conversations` | Authorized role/resource-scoped list/create, with valid `projectId`, `contextType` and optional `contextId` |
| `GET` | `/api/v1/conversations/{conversationId}` | Authorized active participant **and** authorized related business context |
| `GET`, `POST` | `/api/v1/conversations/{conversationId}/messages` | Participant + business-resource permission; cursor pagination for read |
| `GET` | `/api/v1/notifications` | Current recipient only, optionally `isRead` filter |
| `POST` | `/api/v1/notifications/{notificationId}/mark-read` | Recipient only; operation idempotent by effect |

Conversation context uses `contextType` + `contextId` as a **logical polymorphic reference**, not a database FK. Validate Project and business-record consistency on every read/write. An invited Supplier is **not** automatically allowed in a Project-wide chat. Notifications may reference business records but opening a linked record requires a **new authorization check**. An external email/push provider is optional; **in-app notifications and messaging are core functional scope**.

### 4.10 Dashboards, reports and read-only monitoring

| Method | Proposed endpoint | Purpose / authorization |
|---|---|---|
| `GET` | `/api/v1/dashboard` | Server determines role/organization/Project scope; response projection may vary by role |
| `GET` | `/api/v1/reports/procurement-summary` | Authorized M/P read over scoped existing transactions |
| `GET` | `/api/v1/reports/delivery-summary` | Authorized M/E/P scoped delivery view; S restricted to supplier-specific reporting contract |
| `GET` | `/api/v1/supplier/dashboard` | S: own RFQs/quotes/POs/deliveries only |

Reporting is read-only over existing authorized business data; no new Reporting or Analytics entity is part of the 30-entity logical model. Avoid cross-tenant aggregate counts, supplier competitor prices or data exports outside object-level scope.

## 5. Representative request/response contracts

All IDs and names below are **illustrative**. Request DTO keys are candidate JSON-facing names; persistence uses the matching Step 3 entities/attributes as appropriate. None of these examples implies a real server currently exists.

### 5.1 Create a draft Material Request — `POST /projects/{projectId}/material-requests`

```json
{
  "taskId": null,
  "priority": "HIGH",
  "requiredDate": "2026-11-01",
  "items": [
    {
      "materialId": "22222222-2222-4222-8222-222222222222",
      "requestedQuantity": "500.000",
      "unit": "bag",
      "specification": "Cement type per approved site requirement"
    }
  ]
}
```

`priority` labels are **illustrative, not final enum values**. The service determines `projectId` from the authorized path, `requestedByUserId` from auth, and an initial permitted draft state. If the API supports items at create time, creating MR and lines must be consistent; submitting remains a **separate** named command. `D01` makes approved fields immutable.

### 5.2 Create and source a draft RFQ — two-stage operation

**Create:** `POST /projects/{projectId}/rfqs`

```json
{
  "title": "Site cement procurement",
  "currencyCode": "ILS",
  "submissionDeadline": "2026-11-03T12:00:00Z"
}
```

**Set sources on one draft RFQ line:** `PUT /rfq-items/{rfqItemId}/sources`

```json
{
  "sources": [
    { "materialRequestItemId": "33333333-3333-4333-8333-333333333331", "allocatedQuantity": "200.000" },
    { "materialRequestItemId": "33333333-3333-4333-8333-333333333332", "allocatedQuantity": "300.000" }
  ]
}
```

The RFQ line's `requestedQuantity` is `"500.000"` in this **illustrative** example. At issue time validate item/material/specification compatibility, same-Project approved source lineage, exact total and globally available effective allocations. `RFQItemSource` is the **sole persisted source association**. Invited suppliers are selected through the separate draft invitation route. The `POST /rfqs/{rfqId}/issue` body can be empty; the backend evaluates current authoritative state **atomically**. `currencyCode` is frozen once issued.

### 5.3 Submit a supplier quotation — `POST /supplier/quotations/{quotationId}/submit`

**Example draft quote detail before submission** (read projection, not a proposed submit command body):

```json
{
  "quotationId": "44444444-4444-4444-8444-444444444444",
  "rfqId": "55555555-5555-4555-8555-555555555555",
  "currencyCode": "ILS",
  "paymentTerms": "Payment after agreed delivery verification",
  "items": [
    {
      "rfqItemId": "66666666-6666-4666-8666-666666666666",
      "offeredQuantity": "450.000",
      "unitPrice": "24.50",
      "estimatedDeliveryDays": 7
    }
  ]
}
```

The Supplier identity is inferred from its authenticated organization/Supplier profile and active `RFQSupplier` invitation. The server rejects expired, canceled or unauthorized RFQs; nonmatching RFQItem IDs; negative prices; duplicate lines; and a quotation attempting a different currency. Another Supplier must never receive these commercial terms. A draft quote may cover some (not all) RFQ items; submission still requires at least one valid line.

### 5.4 Create a supplier-specific PO — `POST /purchase-orders`

```json
{
  "quotationId": "44444444-4444-4444-8444-444444444444",
  "items": [
    { "quotationItemId": "77777777-7777-4777-8777-777777777777", "orderedQuantity": "300.000" }
  ]
}
```

This is a **candidate award-to-PO command**. The backend resolves RFQ, Supplier, Project, issued currency and authoritative line prices from the selected submitted Quotation and checks cumulative awards before committing. It does **not** accept `supplierId`, `unitPrice` or `currencyCode` from the client as authoritative. If the team chooses a two-stage draft/issue flow, precisely define when a PO counts as existing for D02 cancellation (D02 currently blocks direct RFQ cancellation once **any** linked PO exists). Never require a second Manager approval.

### 5.5 Confirm receiving — `POST /delivery-items/{deliveryItemId}/confirm-receipt`

```json
{
  "receivedQuantity": "200.000",
  "acceptedQuantity": "190.000"
}
```

For example, a Site Engineer may separately create a `DeliveryDiscrepancy` recording 10 damaged units (with the server maintaining one coherent receipt/discrepancy account). **Single confirmation** uses a guarded transaction: if already confirmed, return a safe conflict response; do not overwrite prior quantities, receiver or timestamp. Partial delivery across multiple deliveries is supported; a second confirmation of **this same** DeliveryItem is not. Whether discrepancy creation must be atomic with confirmation needs an explicit design decision (see §11).

### 5.6 Standard error (proposed)

```json
{
  "error": {
    "code": "RFQ_ALLOCATION_CONFLICT",
    "message": "The source quantity is no longer available.",
    "details": [],
    "requestId": "req-example-0001"
  }
}
```

Error codes are illustrative contract identifiers, **not** committed backend enum/status values. Never include stack traces, secret values, other tenant IDs or competing supplier details in a client response.

## 6. Status code and error taxonomy

| HTTP | Typical reason | Example safe application code (proposed) |
|---|---|---|
| `200 OK` | Authorized read or command returning a resource | — |
| `201 Created` | New Project/MR/RFQ/Quote/PO/Delivery created | — |
| `204 No Content` | Successful command with no response body | — |
| `400 Bad Request` | Malformed JSON, invalid ID syntax, invalid filter syntax | `INVALID_REQUEST` |
| `401 Unauthorized` | Missing/invalid/expired authentication | `AUTH_REQUIRED` |
| `403 Forbidden` | Authenticated but actor lacks role/business permission on a resource known to be safely disclosable | `FORBIDDEN` |
| `404 Not Found` | Missing resource **or concealed cross-tenant/cross-supplier resource** | `RESOURCE_NOT_FOUND` |
| `409 Conflict` | Illegal state transition, already confirmed receipt, stale effective allocation, canceled RFQ, duplicate action | `INVALID_TRANSITION`, `ALREADY_RECEIVED`, `RFQ_ALLOCATION_CONFLICT` |
| `422 Unprocessable Content` | Syntactically valid payload violates field/domain constraints (quantity, currency, incompatible item) | `VALIDATION_FAILED`, `CURRENCY_MISMATCH` |
| `429 Too Many Requests` | Throttle on sensitive endpoints | `RATE_LIMITED` |
| `500 Internal Server Error` | Unexpected failure; sanitized response, server-side diagnostics | `INTERNAL_ERROR` |
| `503 Service Unavailable` | Essential backend/database temporarily unavailable | `SERVICE_UNAVAILABLE` |

**Safe resource-existence rule:** Requests to other suppliers' quotations, RFQs not invited to, POs not owned, and buyer Projects should not reveal whether the forbidden record exists; prefer consistent `404` behavior for such opaque resources. `403` is appropriate for explicit role denial where revealing the resource is authorized. Apply the policy consistently for detail, search, aggregates and actions.

**Concurrency errors:** when issue/cancel/award/receipt races occur, roll back failed transactions and return a stable `409`, not a partial success. Exact database isolation strategy is unresolved.

## 7. Authorization policy by operation (minimum gate)

| Command/read | Coarse role | Required object-level checks | D-rule |
|---|---|---|---|
| Create/update Project | M | Same construction Organization; membership/management policy | Step 2 |
| Create/edit MR | E | Assigned Project; editable state; original requester/authorized exception policy | D01 |
| Approve/reject/request MR modification | M | Own authorized Project, pending review; atomic history | D01/D04 |
| Issue/cancel RFQ | P | Own authorized Project, same-Project approved sources, effective allocations, PO existence guard | D02/D04 |
| Read invited RFQ / create quote | S | Current Supplier organization, active `RFQSupplier` invitation, eligible response window | D06 |
| Read supplier quotation | S | Own supplier identity matches Quotation supplier; no competitor data | D06 |
| Compare quotations | P/M (read only for M) | Buyer organization/project ownership; all comparison records within authorized RFQ | D06 + Step 2 |
| Create/issue supplier PO | P | Authorized Project and selected eligible Quote/RFQ/Supplier/lines | D03/D04 |
| Read supplier PO/delivery | S | PO supplier matches current Supplier; Delivery inherits that PO | D06 |
| Dispatch delivery | S | Supplier-owned PO/shipment, valid logistics transition | D04/D06 |
| Confirm receipt | E | Authorized receiver of Project derived through Delivery → PO → RFQ; not previously confirmed | D05 |
| Send/read message | M/E/P/S with resource access | Explicit participant AND conversation's linked Project/context authorization | D06 |
| Read/mark notification | Recipient | `notification.recipientUserId == currentUserId` | Step 3 |
| Platform admin operations | A | Explicit support/account capability; no implicit tenant business-data privileges | Open security decision |

RBAC is only the first gate; a multi-role user must still satisfy **all** required business-context and object-ownership conditions. Query-time filtering cannot be replaced by filtering after loading unscoped data. Full policy matrix and exceptional administration scope belong to Step 4.4.

## 8. Critical state and consistency workflows

### 8.1 RFQ issue and cancellation (D02, D03, D04)

```mermaid
sequenceDiagram
    participant C as Web/Mobile
    participant API as API layer
    participant S as RFQ Application Service
    participant P as Authorization policy
    participant DB as Relational DB
    C->>API: POST /rfqs/{id}/issue
    API->>S: IssueRFQ(actor,id)
    S->>P: Check procurement + Project access
    P-->>S: Permit / deny
    S->>DB: Begin transaction + concurrency protection
    S->>DB: Verify approved same-Project sources, qty, invitees, deadline, currency
    alt Valid and available
        S->>DB: Persist issued transition + effective allocations
        DB-->>S: Commit
        S-->>API: Success
        API-->>C: 200/204 (fixed in OpenAPI)
    else Invalid / concurrent allocation
        S->>DB: Roll back
        S-->>API: Domain conflict
        API-->>C: 409/422 safe error
    end
```

Issue is a named command, not generic status PATCH. Cancel uses a separate **atomic** check for existence of **any** linked PO, preserves historical `RFQItemSource` and releases effective allocations only where permitted. Canceling an RFQ after a PO exists is never a side effect of `DELETE /rfqs/{id}`. Eventual notifications may be triggered after commit without making external provider availability a prerequisite for a valid business commit.

### 8.2 PO issuance and receiving

- PO creation/issuance must validate candidate supplier selection, QuoteItem lineage and cumulative awarded quantities under transaction. Exactly **one Supplier per PO**; currency inherited from RFQ. A post-issue PO amendment/cancel request has **no approved command** yet.
- Shipment creation/update must validate every DeliveryItem's parent PO item relationship and total quantities; over-shipment or disputes cannot be silently discarded.
- Receipt confirmation is a single atomic transition per DeliveryItem, with received/accepted quantities, actor and timestamp; a race yields one success and one conflict. Later corrections are a separately approved exception workflow, not an ordinary PATCH.

## 9. Security, reliability and interoperability requirements

1. **Authentication:** consistent backend verification on Web and Mobile; protect local token storage appropriately once the auth approach is chosen; never commit passwords/tokens/secrets.
2. **Authorization:** zero trust in client-supplied `organizationId`, `supplierId`, status and ownership assertions; server derives authoritative context.
3. **Validation:** validate DTO shape, UUIDs, lengths, positive quantities, compatible units, monetary strings, ISO currency format, calendar dates and UTC deadlines; DB constraints also protect rows.
4. **Privacy:** supplier-facing responses, export functions, paginated results and errors must not expose competitors or buyer internal MR sourcing. Never log password or authentication token payloads.
5. **CORS and client hosting:** enumerate trusted web origins only when deployment arrangements are known; mobile HTTP transport and local development must be configured explicitly.
6. **Retry/idempotency:** read operations are naturally retryable; `submit`, `issue`, `cancel`, create-PO and receipt commands must handle accidental retries safely. A proposed `Idempotency-Key` header may help, but **durable token storage, deduplication window and persisted schema are not approved**. Until resolved, implement unique/transition/transaction safeguards and a documented client reconciliation strategy; never blindly retry writes that might have committed.
7. **Optimistic locking:** ETags / `If-Match` or a version field might prevent lost updates, but a persisted `version` column is **not in the approved logical model**. Select a scheme explicitly before coding; do not assume it exists.
8. **Rate limits and input bounds:** define payload sizes and authentication throttles before exposing publicly; exact limits and infrastructure pending.
9. **Logging:** correlated request IDs and sanitized operational errors. Existing Step 3 model does not declare a generic audit log entity; decide audit storage separately if needed beyond decision/status metadata.
10. **External notification adapters:** email/push are optional; core in-app notification and messaging records remain functional; external send failures do not unwind an already committed business transition.
11. **Version policy:** changes incompatible with `v1` clients require deliberate compatibility/deprecation policy; Web and Mobile both derive typed clients or DTOs from one reviewed OpenAPI document.

## 10. Test contract and traceability matrix

| Test ID | API verification scenario | Expected behavior | Source/use case |
|---|---|---|---|
| API-01 | Web and Mobile call equivalent allowed use cases | Same JSON contract, policy and state validation | Step 4 baseline |
| API-02 | E tries editing approved MR | Reject; no changed item | D01 / UC-15 |
| API-03 | M approves eligible MR | Guarded transition and decision history | UC-07 / D01 |
| API-04 | RFQ aggregates **two approved MRs of same Project** | Accepted with compatible units and available quantities | Step 3 / UC-25 refined |
| API-05 | RFQ sources different Project / unapproved MR | Reject; no effective allocation | Step 3 RFQ-02/03 |
| API-06 | Two concurrent RFQ issue commands compete for last source quantity | At most valid available allocation commits | D02 |
| API-07 | Draft RFQ canceled | No effective reservation; history preserved | D02 |
| API-08 | Issued RFQ without PO canceled | Effective allocation released transactionally; source history retained | D02 |
| API-09 | RFQ with **any** linked PO canceled | Conflict; RFQ and allocations unchanged | D02 |
| API-10 | Supplier requests another Supplier's quotation | Opaque deny with no confidential data | D06 / UC-38 |
| API-11 | Invited Supplier requests buyer Project directory | Denied, invitation does not imply project membership | D06 |
| API-12 | Supplier quote/PO uses mismatched currency | Reject; RFQ currency authoritative | D03 |
| API-13 | PO awarded to multiple suppliers in one record | Reject; each PO exactly one supplier | Step 3 / UC-31 |
| API-14 | Supplier dispatches other Supplier's shipment | Deny via PO ownership check | D06 / UC-41 |
| API-15 | Supplier attempts site receiving | Deny, E receiver only | UC-18 / D05 |
| API-16 | Two receipt confirmations for same DeliveryItem | Exactly one success; snapshot preserved | D05 |
| API-17 | Received vs accepted discrepancy | Quantities preserved independently; discrepancy valid | UC-20 / D05 |
| API-18 | Nonparticipant/unauthorized context sends message | Deny; cannot infer access from Project ID or RFQ invitation | UC-43 / D06 |
| API-19 | User requests other user's notification | Deny without leaking private message | Step 3 MSG-05 |
| API-20 | Admin with no tenant business permission fetches quotations | Deny pending explicitly approved exception | Step 4.1/4.2 |
| API-21 | Unauthorized data shown through search/cursor/report | No leaks in counts, details or errors | D06 / Step 4.2 |
| API-22 | Invalid state transition via arbitrary status PATCH | No generic route; named commands validate transition | D04 |
| API-23 | External push/email provider unavailable | Business transaction remains committed; core in-app behavior separately verified | Step 4 baseline |

These are **planned contract tests**, not a report of executed tests. Before implementation, map each proposed route to an OpenAPI operation ID, a permission policy, a test owner, and one or more Step 2 use cases.

## 11. Decisions and blockers to close before implementation

| ID | Open question / source conflict | Required action / owner artifact |
|---|---|---|
| API-O01 — PARTIAL | ADR-007 session/transport/DTO/error/expiry/revocation contract ACCEPTED; provisioning/recovery endpoints excluded and broader governance OPEN | Implement/test [session contract](AUTHENTICATION_SESSION_CONTRACT.md); arrange synthetic accounts/HTTPS separately |
| API-O02 | Exact D04 enum names, every legal transition, and actor/project guard per edge | Confirm in Step 3 state-machine addendum, then Step 4.4/OpenAPI |
| API-O03 | Submitted quotation edits allowed in UC-39, but Step 3 post-submission amendment policy undecided | Explicit business approval; no silent edit route |
| API-O04 | Durable award selection representation, quote/PO draft-vs-issue timing and PO existence for D02 | Clarify application/ERD flow before implementing award endpoints |
| API-O05 | Quantity/money scale, rounding, allowed units and price calculation | Technical ADR + DB rules, then JSON Schema |
| API-O06 | Idempotency, concurrency/ETag approach and any required persistence | ADR; update logical model if new persisted fields/entities needed |
| API-O07 | Admin tenant business-content access, impersonation and operational-log visibility | Step 4.4 explicit least-privilege policy |
| API-O08 | Receiving discrepancy atomicity, attachment transport, and authorized receipt correction | Step 3 business/process review + security/storage ADR |
| API-O09 | Supplier delivery state semantics: who may mark physical arrival; exact logistics transitions | Step 3 D04 transition definition |
| API-O10 | API naming, filter syntax, pagination limits, response envelopes, 200-vs-204 choices | Publish reviewed OpenAPI 3.x YAML/JSON |
| API-O11 | Step 2 UC-25 describes one source MR; Step 3 approved multi-MR RFQ | Synchronize UC-25 in Step 2 documentation; retain Step 3 invariant |
| API-O12 | Step 2 Supplier Projects “Limited” wording may imply Project access contrary to D06 | Clarify role and actor matrices: supplier sees permitted transaction context only |
| API-O13 — PARTIAL | TaskMaterialRequirement writers are product-approved by TM-03/TM-04 in the [Task Management contract](../design/TASK_MANAGEMENT_CONTRACT.md), while independent technical/security review and supplier data/catalog administration boundaries remain open | Apply the approved Task writer matrix only after its technical gate; separately clarify supplier/catalog administration before exposing those write routes |
| API-O14 | Delivery/PO dispute, post-issue cancellation and amendment endpoints | Outside approved happy path; do not expose until designed |
| API-O15 | URL structure and write-up dependencies for missing optional endpoints, if any | Step 4.3 review; no scope creep beyond 14 approved modules |

**API-O13 Supplier Catalog disposition.** The Supplier product-scope portion is resolved by [S33-01 through S33-07](../design/SUPPLIER_CATALOG_CONTRACT.md#1-product-owner-decision-record-s33-01--s33-07) and the authorization rows in §4.3. Schemas and routes are implemented on #55 and locally verified, not merged or independently approved. This does not resolve the separate TaskMaterialRequirement portion.

## 12. Engineering review gate — Step 4.3

- [x] API families cover all 14 functional modules from Step 2 and the five roles (admin separate).
- [x] Web and Mobile share **one** proposed REST contract; core business logic lives in backend.
- [x] D01–D06 are reflected in commands, state/quantity guards and supplier-specific reads.
- [x] API does not introduce unauthorized stored entities or a redundant RFQ–MR header association.
- [x] Supplier data isolation applies to list/detail/actions/aggregations and messages.
- [x] Representative DTOs, error taxonomy, diagrams and negative tests are documented.
- [x] Source reconciliation issues and implementation-dependent choices are explicit.
- [ ] Confirm 4.1 and 4.2 review conditions and resolve or accept open items with owners.
- [x] ADR-007 auth routes/DTOs/session lifecycle recorded as accepted design, not implemented OpenAPI.
- [ ] Agree on remaining business routes/OpenAPI schemas and exact transition tables; implement/verify auth contract.
- [ ] Validate diagram renderer and generate **the actual OpenAPI definition** after decision review.
- [ ] Team/supervisor signoff; **do not mark approved or merge to `main` solely because this draft exists**.

**Disposition:** **PROPOSED — PASS WITH CONDITIONS** as an architecture-level contract plan. No endpoint is asserted to be implemented or tested.

**Next document:** Step 4.4 — `docs/architecture/SECURITY_AND_AUTHORIZATION.md`, followed by Step 4.5 `DEPLOYMENT_VIEW.md` and Step 4.6 `ARCHITECTURE_DECISIONS.md`.
