# BuildPro — Security and Authorization Design

**Stage:** Step 4.4 — System Architecture  
**Status:** Mixed — approved D01–D06 and SEC-08, plus accepted ADR-007 session contract; other implementation proposals/open policies retain their labels. Backend ADR-007 authentication is implemented with [local security/API/PostgreSQL evidence](../implementation/AUTHENTICATION_VERIFICATION.md); SEC-08 is an approved policy decision, not an implementation claim, and broader procurement controls remain requirements rather than proven implementations.
**Target path:** `docs/architecture/SECURITY_AND_AUTHORIZATION.md`  
**Scope:** Web Application, Mobile Application, shared REST API, backend modules, relational data and optional external adapters  
**Baseline:** Step 2 functional scope; approved Step 3.7 business decisions D01–D06; Step 4.0–4.3 proposed architecture

## 0. Document authority and decision boundaries

### 0.1 Reviewed source documents

- `docs/requirements/SCOPE_BASELINE.md`
- `docs/ROLE_PERMISSION_MATRIX.md`
- `docs/analysis/ACTOR_MODULE_MATRIX.md`
- `docs/analysis/USE_CASES.md`
- `docs/analysis/MODULES.md`
- `docs/design/DOMAIN_MODEL.md`
- `docs/design/ENTITY_RELATIONSHIPS.md`
- `docs/design/ERD.puml`
- `docs/design/DATABASE_RULES_AND_CONSTRAINTS.md`
- `docs/design/DECISIONS.md`
- `docs/architecture/ARCHITECTURE_BASELINE.md`
- `docs/architecture/SYSTEM_CONTEXT.md`
- `docs/architecture/CONTAINER_AND_COMPONENT_DESIGN.md`
- `docs/architecture/API_CONTRACT_PLAN.md`

### 0.2 Decision hierarchy

1. **Approved scope and actors:** Step 2 defines core features, five roles, use cases, and Web + Mobile coverage.
2. **Approved business/security invariants:** Step 3.7 D01–D06 take precedence over older Step 2 phrasing where those documents differ. Especially D06 supersedes descriptions implying generic Supplier project visibility.
3. **Accepted authentication decision:** ADR-007 was explicitly approved by the project requester on 2026-10-24. Its [session contract](AUTHENTICATION_SESSION_CONTRACT.md) and [one technical table](../design/AUTHENTICATION_SESSION_SCHEMA.md) are accepted design scope, now implemented for the backend with separate test evidence; this does not approve all Step 4 documents.
4. **Approved Material Catalog decision:** SEC-08 Option A was confirmed by the project owner on 2026-10-25 as the team decision agreed by Ahmad and Alaa. Alaa's agreement was communicated privately outside GitHub and is not represented as a GitHub review. The policy is recorded in Section 4.3.1 and remains separate from implementation/test evidence.
5. **Other proposals/unresolved details:** Layering/API examples retain their source status. Do not silently approve broad System Administrator commercial access, additional security tables, state codes or correction/amendment paths. Session consequences of identity changes are settled by ADR-007; authority to perform those changes remains separate policy.

**Classification used below:**

- **[APPROVED]** Direct requirement, role responsibility, entity relationship or D01–D06 decision in the supplied sources.
- **[PROPOSED]** Recommended technical enforcement compatible with those decisions, not yet formally selected.
- **[OPEN]** Requires a documented choice before implementation or release.

This file is an **architecture/security contract**, not evidence of a penetration test or a functioning authorization implementation. The 30-entity business model remains unchanged; ADR-007 explicitly authorizes one separately documented technical session table.

## 1. Security objectives and protected assets

BuildPro is a multi-organization B2B construction and procurement platform. Users access it through Web and Mobile; **all authorization decisions must be enforced by the backend**, not by hidden UI elements. [APPROVED]

| Asset | Security objective | Examples of unacceptable outcomes |
|---|---|---|
| User accounts and role assignments | Identity integrity; least privilege | Disabled user submits a PO; user assigns themself Procurement role |
| Buyer organization / Project records | Tenant and Project isolation | Company A user reads Company B's Tasks or Material Requests |
| Approved Material Requests and source allocations | Authorized decisions and immutability | Engineer edits approved quantity; another Project's line is sourced into RFQ |
| RFQs and invitations | Scoped disclosure | Uninvited Supplier obtains RFQ or buyer Project directory |
| Supplier Quotations and commercial terms | Supplier confidentiality | Supplier A sees Supplier B's price, payment terms, or award notes |
| Purchase Orders and Deliveries | Ownership and business-action integrity | Supplier dispatches against another Supplier's PO |
| Receiving decisions | Accurate, one-time confirmation | Supplier self-certifies acceptance; repeated confirmation rewrites evidence |
| Conversations, Messages, Notifications | Participant/recipient isolation | RFQ invitee reads an unrelated project conversation; user reads another inbox |
| Audit/operational records and secrets | Accountability and credential protection | Logs expose bearer tokens, passwords or confidential quotation bodies |

**Security goals [PROPOSED]:** confidentiality, integrity, availability, traceability, safe failure, and predictable access across Web and Mobile clients. These are security design goals rather than new business modules.

## 2. Security boundaries and enforcement points

```mermaid
flowchart TB
    WEB[Untrusted Web Client] -->|Authenticated HTTPS API| EDGE[REST API Boundary]
    MOB[Untrusted Mobile Client] -->|Authenticated HTTPS API| EDGE
    EDGE --> AUTHN[Identity and Account Validation]
    AUTHN --> AUTHZ[RBAC + Tenant/Project/Resource Policies]
    AUTHZ --> APP[Application Services and Domain Transitions]
    APP --> DATA[Authorized Persistence Queries + Transactions]
    DATA --> DB[(Shared Relational Database)]
    APP --> OUT[Optional Notification / File Adapters]
    OUT --> EXT[External Provider]
    style WEB fill:#f4f4f5,stroke:#71717a,color:#222
    style MOB fill:#f4f4f5,stroke:#71717a,color:#222
    style AUTHZ fill:#e8f4ff,stroke:#2563eb,color:#172554
```

| Boundary | Policy | Status |
|---|---|---|
| TB-01 Client → API | Every protected request requires authenticated, active user context; client-supplied IDs are untrusted | [APPROVED] principle |
| TB-02 Buyer organization → Project | Resolve buyer tenant and enforce Project ownership and relevant User/ProjectMember permission | [APPROVED] principle |
| TB-03 Buyer ↔ Supplier organization | D06 permits only explicitly invited or owned procurement resources to cross tenants. RFQ invitations grant no Project membership. The sole catalog exception is the limited [S33-05 pre-RFQ read grant](#432-s33-05--supplier-catalog-discovery). | [APPROVED] D06 and S33-05 product policy. S33-05 technical review pending. |
| TB-04 System Administrator → tenant commercial content | Platform administration is distinct from commercial approval/read privileges; exception access needs explicit policy | [OPEN] exception policy |
| TB-05 Backend → data | Queries and commands filter/check authorized records before reading or updating; database constraints remain defense in depth | [PROPOSED] implementation |
| TB-06 Backend → optional providers | Use backend-controlled credentials, least shared data and access checks; provider is not an authorization authority | [PROPOSED] implementation |

**Trust invariant:** Knowledge of a UUID, Project name, Supplier ID, message link or URL is **never** proof of permission. [APPROVED D06 / PROPOSED generalization]

## 3. Identity, account context and authentication

### 3.1 Authoritative identity and tenancy

[APPROVED] The logical model contains `Organization`, `User`, `Role`, `UserRole`, `ProjectMember`, and `Supplier`; a user can have **multiple roles**. Ordinary business users belong to an Organization; the logical model permits organization-independent platform administrators. An active account and valid business relationship must be verified for sensitive operations.

[PROPOSED] For each request, construct a **server-authoritative Principal** with:

```text
Principal {
  userId                  // authenticated identity
  accountActive           // checked against current trusted state
  organizationId?         // resolved from User, not blindly from a request
  organizationActive?     // if applicable
  roles[]                 // effective current UserRole assignments
  supplierId?             // resolved through Supplier.organization_id, when relevant
  selectedContext?        // only if the model explicitly supports such context
}
```

The shape is explanatory pseudocode, **not a new persisted entity**, authentication token schema or instruction to accept `supplierId` from callers.

- **[APPROVED ADR-007]** Validate current session/user/organization/roles from the primary on every protected request; no positive authentication cache or stale replica. Apply committed revocation and expiry under the session contract.
- **[PROPOSED]** A role can authorize an *action category* but not a cross-tenant or cross-Project object.
- **[APPROVED]** Multiple roles combine relevant capabilities only within the business contexts for which the user is authorized. The union of roles **cannot override** ownership, Project membership, invoice/quote confidentiality or state guards.
- **[APPROVED ADR-007]** Active organization-less accounts require an explicit current SYSTEM_ADMINISTRATOR role to authenticate, without implicit tenant commercial access. **[OPEN / outside #11]** Multi-organization membership/switching remains unsupported; the model describes one organization per ordinary User.

### 3.2 Authentication/session handling — ADR-007 accepted, backend implemented

See [executed backend verification](../implementation/AUTHENTICATION_VERIFICATION.md) for acceptance evidence and client/deployment limits.

The explicit 2026-10-24 approval selects PostgreSQL opaque sessions, Web Secure/HttpOnly cookies and Mobile secure-storage bearer credentials. The canonical [session contract](AUTHENTICATION_SESSION_CONTRACT.md) defines creation, validation, deadlines, CSRF, rate limiting, transport-bound DTOs, secret handling, identity locks, revocation and required tests; use it instead of the superseded JWT proposal.

- Initial configurable idle/absolute lifetimes are 30 minutes / 8 hours. A 60-second conditional activity-write interval conservatively reduces writes without delaying expiry or any validation/revocation read. Expired/revoked sessions cannot renew.
- Every protected request checks current primary state. Password/role/user-status changes and organization deactivation atomically revoke affected sessions; reactivation never restores them. Post-commit validation rejects old sessions; in-flight business commands must apply transactional authorization checks.
- Web login/logout and unsafe cookie-authenticated operations require explicit antiforgery validation. Native bearer transport cannot fall back to cookies. No raw Web secret reaches JavaScript; Mobile secrets use OS-backed secure storage.
- One additional technical table is authorized by the [schema extension](../design/AUTHENTICATION_SESSION_SCHEMA.md); the 30-entity business model is unchanged. No RefreshToken or AuditLog store is approved. Secret-redacted operational logs are not a new audit subsystem.
- Provisioning/recovery/MFA/admin endpoints and full client screens are excluded from #11 unless explicitly assigned; broader account/role governance remains OPEN. HTTPS/device trust, synthetic accounts and secure-storage dependency selection require their documented operational work before use.

## 4. Authorization model: RBAC AND resource access

### 4.1 Rule for all protected operations

```text
ALLOW(action, actor, resource, requestedMutation) ONLY IF:
    actor is authenticated
AND actor account (and relevant Organization) is active
AND one of actor's current Roles grants the required action capability
AND the actor is authorized within the required Organization / Project context
AND the specific resource belongs to that context
AND all additional Supplier, membership or conversation-participant checks pass
AND the target business state allows the requested operation
AND the input and referenced objects pass domain integrity rules
OTHERWISE: DENY, without leaking restricted data.
```

**Important nuance:** Resource permission is not always `ProjectMember` alone. Buyer-side authorization may use the applicable Project assignment/management policy, while Supplier-side authorization uses an explicit invitation, ownership or conversation grant. **Do not add Supplier as generic ProjectMember** to implement invitations. [APPROVED D06]

**[PROPOSED]** Implement a deny-by-default policy service invoked from each relevant application use case, and restrict database reads/updates to already-authorized scope. Use a single policy definition for mobile and web; UI permission hints are never authoritative.

### 4.2 Role legend

- **M:** Project / Company Manager (buyer organization).
- **E:** Site Engineer (buyer organization).
- **P:** Procurement Officer (buyer organization).
- **S:** Supplier (supplier organization).
- **A:** System Administrator (platform capability, not an implicit superuser for tenant commercial records).
- **R:** read/monitor within authorized context; **W:** eligible to perform designated command within authorized context; **—:** not permitted by that role alone.

### 4.3 Minimum permission policy matrix

The table summarizes authoritative Step 2 responsibilities corrected by approved Step 3 decisions. **Every non-dash cell is conditional on Section 4.1.** `M R`, `E W`, etc. do not confer access to *all* records of that type.

| Protected operation | M | E | P | S | A | Additional mandatory guard |
|---|---|---|---|---|---|---|
| Create/manage Project and memberships | W | — | — | — | — | Own active construction organization; approved Project policy below |
| Read assigned Project/Task | R | R | R | — | — | Buyer organization and appropriate Project assignment/management scope |
| Manage Project Tasks | W | W assigned* | R | — | — | Same authorized Project; assigned E may start/complete and create/update requirement quantity only; see Task contract |
| Read global shared Material Catalog | R | R | R | R | — | Authenticated active identity with an eligible role; global shared reference data; no anonymous or implicit A access [APPROVED SEC-08] |
| Create/update global shared Material Catalog | — | — | W | — | — | P only; strict backend authorization and validation; referenced-material integrity guard; deletion excluded from MVP [APPROVED SEC-08] |
| Read own Supplier Catalog | — | — | — | R | — | Valid session and active user with current S in the owning active Supplier Organization. Read only the owner's profile and retained listings, including when the profile is `INACTIVE`. Other Suppliers' private records are outside this grant. |
| Create/update/manage own Supplier Catalog | — | — | — | W | — | Same current eligibility and owning-organization scope, rechecked in the transaction. Listing create/PATCH requires an `ACTIVE` profile. Permitted profile updates and activation/deactivation follow the [Supplier Catalog lifecycle](../design/SUPPLIER_CATALOG_CONTRACT.md#4-supplier-lifecycle-and-retention). |
| Discover Supplier Catalog before RFQ | — | — | R | — | — | S33-05 only. Current P in an active Construction Company and active Supplier in an active Supplier Organization. Product-approved scope, technical review pending. |
| Create/edit draft Material Request | — | W | — | — | — | E has Project access, allowed draft/returned status, appropriate requester scope |
| Read Material Requests | R | R | R | — | — | Buyer Project membership and authorized purpose |
| Approve/reject/request MR modification | W | — | — | — | — | Manager for same Project, submitted request, decision recorded (D01/D04) |
| Create/issue/cancel RFQ | — | — | W | — | — | Buyer Project, source allocation, supplier invitations; cancellation PO guard (D02/D04) |
| Read RFQ | R | — | R/W | R limited | — | S: active authorized `RFQSupplier` invite only; no broad Project access |
| Create/edit/submit own Quotation | — | — | — | W | — | S: invited, supplier matching, allowed deadline/state; competitor separation |
| Read supplier quotations | R | — | R | R own only | — | M read-only, P buyer authorized; S supplier ownership; no competitor data |
| Material Request decision history | R for own organization | R for current Project-member originator | — | — | Foreign and other out-of-scope reads are concealed |
| Compare quotations / select supplier | R only | — | W | — | — | Supplier selection solely P; no second Manager approval |
| Create/issue Purchase Order | — | — | W | — | — | Valid selected quote, same RFQ and supplier, single currency, transition guard |
| Read Purchase Order | R | R | R/W | R own only | — | S: `PO.supplier_id` matches principal Supplier; buyer Project guard |
| Update Delivery shipment/status | — | — | R | W | — | S: parent PO owned by own Supplier, legal transition |
| Read Delivery information | R | R | R | R own only | — | Buyer Project vs supplier PO ownership |
| Confirm receiving / report discrepancy | — | W | R | — | — | E assigned to receiving Project; immutable single confirmation (D05) |
| Send/read contextual Messages | Eligible | Eligible | Eligible | Eligible | — | Active `ConversationParticipant` **AND** authorized linked resource |
| Read/mark Notifications | Own | Own | Own | Own | Own | `recipient_user_id = currentUserId` only |
| Read role-scoped Dashboard / Reports | R | R limited | R | R own only | Platform only | Aggregates scoped BEFORE query; no unauthorized count/metadata leak |
| Manage platform accounts, roles, settings | — | — | — | — | W | Specific admin capability; changes validated and recorded |
| Read tenant business records as A | — | — | — | — | **Not by default** | [OPEN] Explicit exceptional/support access decision required |

### 4.3.1 SEC-08 — Global Shared Material Catalog

**Status: [APPROVED] on 2026-10-25.** The project owner confirmed that Ahmad and Alaa agreed to **Option A — Global Shared Material Catalog**. Alaa's agreement was communicated privately outside GitHub, not through a GitHub review. This is team-decision evidence; it is not evidence that Issue #12 is implemented, tested, reviewed in a Pull Request or merged.

- `MaterialCategory` and `Material` form one global shared reference catalog. They are not organization-owned records; do not add `organization_id`, new business entities or ERD changes for this decision.
- Authenticated, active Managers, Site Engineers, Procurement Officers and Suppliers may read the shared catalog. Manager, Site Engineer and Supplier access is read-only for the MVP.
- Procurement Officers alone may create and manage shared categories/materials, subject to strict backend role authorization and input/domain validation. System Administrator status alone grants no shared-catalog capability and, specifically, no commercial catalog management authority.
- A Material already referenced by a business operation must not be updated in a way that changes its name, category, default unit or specification. Category renaming cannot change the historical classification of referenced Materials. The approved [Material Catalog Database Contract](../design/MATERIAL_CATALOG_DATABASE_CONTRACT.md) defines the future transactional reference-check and lock protocol; it is not implemented by the decision record.
- Material and MaterialCategory deletion is outside the MVP. `SupplierMaterial` management remains outside Issue #12 and belongs to its separate feature.
- Duplicate keys, validation limits, Unicode normalization behavior, safe-update rules and conflict semantics are **APPROVED** in the [Material Catalog Database Contract](../design/MATERIAL_CATALOG_DATABASE_CONTRACT.md). The selected PostgreSQL `xmin` mechanism is now implemented as shadow concurrency metadata without a physical user-defined column; detail and conditional PATCH APIs use strong ETag/`If-Match`. The fail-closed reference guard covers every currently implemented Material FK, and future Material-reference features must extend that coverage and its tests.

**[APPROVED]** Site Engineer may record receiving, partial receiving and discrepancies (UC-18–UC-20); Supplier may update logistics but **cannot confirm site acceptance**. Manager sees quotes and procurement activity but does not select Supplier, issue RFQs or create POs unless separately holding P. A System Administrator role alone does not enable normal commercial actions.

### 4.3.2 S33-05 — Supplier Catalog discovery

**Status:** Product-owner approved on 2026-11-18 in [Issue #33](https://github.com/BuildPro-Team/BuildPro/issues/33). Implemented and locally verified on unmerged Draft PR #55. Independent security and technical review remain pending.

TB-03 and ID-10 default to cross-organization denial. The S33-05 exception covers only the three catalog GET routes in the [Supplier Catalog contract](../design/SUPPLIER_CATALOG_CONTRACT.md#s33-05-limited-cross-organization-discovery). An authenticated active user must have a current Procurement Officer role in an active Construction Company. Only active profiles of active Supplier organizations and the buyer DTOs are visible. Enforce these predicates before detail, search, filtering, counts and pagination. Manager-only and Administrator-only accounts receive no grant. A mixed-role account must meet the same buyer organization and role requirements.

[D06](../design/DECISIONS.md#d06--supplier-resource-access) continues to govern Project, RFQ, quotation, PO, delivery and conversation resources. Buyer catalog discovery exposes only the allowed directory and listing fields. Supplier management remains organization-owned. SEC-08 continues to govern only the separate global Material Catalog and supplies no Supplier listing management grant. [F55-01 evidence](../implementation/SUPPLIER_CATALOG_DELIVERY.md#backend-findings-and-verification) distinguishes `401` after session invalidation, `403` for ineligible actors (including in-flight writes denied after acquiring locks), and `404` for absent or concealed resources. Denied requests leave catalog rows and revisions unchanged in the tested cases.

### 4.4 Multi-role authorization examples

| Actor/context | Request | Expected decision |
|---|---|---|
| Manager + Procurement Officer for buyer Project A | Issue RFQ for approved Project A requests | Eligible, subject to source and state checks |
| Same dual-role user | Source a MaterialRequestItem from buyer Project B without B access | **DENY** |
| Site Engineer on Project A | Confirm Project A DeliveryItem once | Eligible, subject to receiving and state guards |
| Site Engineer on Project A | Confirm Project B DeliveryItem | **DENY** |
| Supplier invited to RFQ in Project A | Read limited invited RFQ view | Eligible, invitation/status checks apply |
| Same Supplier | Fetch Project A task list or ProjectMember records | **DENY** (RFQ invite is not Project membership) |
| Supplier with Supplier A role | Fetch Supplier B quotation, PO, Delivery or catalog draft | **DENY** |
| Platform administrator | Approve buyer Material Request | **DENY** without a separately authorized buyer business role and correct Project context |

## 5. Resource-scoping and ownership proof chains

The following are the **authoritative logical relationships** needed by policy checks. They are not instructions to duplicate or add foreign keys beyond the approved ERD.

| Resource / scope | How to establish scope | Enforcement implication |
|---|---|---|
| `Project` | `Project.organization_id` | Buyer tenant must match; role/membership appropriate |
| `Task` | `Task.project_id → Project` | Permission inherited from authorized Project and task policy |
| `MaterialRequest` | `MaterialRequest.project_id → Project` | E requester/Project; M decision; P sourcing/read |
| `MaterialRequestItem` | `MaterialRequestItem.material_request_id → MaterialRequest → Project` | Approved + same-Project source validation |
| `RFQ` | `RFQ.project_id → Project` | Buyer P/M by Project; Supplier by explicit `RFQSupplier` only |
| `RFQItemSource` | `RFQItem → RFQ → Project` **and** `MaterialRequestItem → MaterialRequest → Project` | Both paths must resolve to same Project; only provenance junction |
| `RFQSupplier` | `(rfq_id, supplier_id)` | Supplier access only to its own invited RFQ projection |
| `Quotation` | `Quotation.rfq_id`, `Quotation.supplier_id` | Buyer eligible roles by RFQ Project; S only same Supplier |
| `QuotationItem` | `QuotationItem → Quotation` and related RFQ item | Matching RFQ; quotation owner confidentiality |
| Quotation comparison and selection | `Quotation → RFQ → Project`; `RFQSupplier` and current Supplier profile/organization | Owning-organization Manager or Procurement Project member compares eligible offers. Only the Procurement member issues on an active Project. |
| `PurchaseOrder` | `PurchaseOrder → RFQ → Project`; `PurchaseOrder.supplier_id → Supplier → Organization` | Owning-organization Managers and Procurement Project members read. Active users with the Supplier role in the owning Supplier organization read its issued orders, including after profile deactivation. |
| `PurchaseOrderItem` | `PurchaseOrderItem → PurchaseOrder` | Inherit PO scope and cross-check QuoteItem lineage |
| `Delivery` | `Delivery.purchase_order_id → PurchaseOrder` | Supplier logistics only for own PO; buyer Project read/receive |
| `DeliveryItem` | `DeliveryItem → Delivery → PO → RFQ → Project` | Assigned Site Engineer confirms once. Shipment writes and receipt confirmations serialize on the parent PO row. |
| `DeliveryDiscrepancy` | `Discrepancy → DeliveryItem` | Buyers see the site description and receipt identity. Suppliers see type and quantity on owned orders. |
| `Conversation` | `Conversation.project_id` + optional `context_type/context_id` | Project/context linkage valid; **not** broad access for invited S |
| `Message` | `Message → Conversation` | Actor is participant **and** may access referenced context |
| `Notification` | `Notification.recipient_user_id` | Only recipient can read/mark; target entity checked again on navigation |

### 5.1 Supplier RFQ policy example

```text
CanSupplierReadRFQ(principal, rfqId):
  require authenticated active User with Supplier role
  supplier = Supplier WHERE supplier.organization_id == principal.organizationId
  require supplier exists and is active/eligible under approved account rules
  invitation = RFQSupplier WHERE rfq_id == rfqId AND supplier_id == supplier.id
  require invitation exists and permits this operation under RFQ lifecycle
  return only the supplier-safe RFQ projection

NEVER authorize by:
  (a) knowing rfqId, (b) the buyer Project ID,
  (c) any RFQSupplier row belonging to another Supplier,
  (d) a catalog listing or a generic Project visibility flag.
```

The approved [RFQ MVP contract](../implementation/RFQ_MVP.md) grants Supplier reads only for an `INVITED` row on an issued RFQ and an active Supplier profile. The submission deadline limits response eligibility. Cancellation transitions invitations to `REVOKED` and conceals the RFQ from Supplier views.

### 5.2 Supplier quotation and delivery checks

```text
CanSupplierReadQuotation(principal, quotationId):
  require Supplier capability and current supplier organization mapping
  q = authorized query on Quotation
  require q.supplier_id == current Supplier.id
  require q.rfq_id belongs to an issued RFQ with current Supplier invitation in INVITED state
  return own quotation only

CanSupplierUpdateDelivery(principal, deliveryId):
  require Supplier capability and current supplier organization mapping
  require Delivery.purchase_order_id → PurchaseOrder.supplier_id == current Supplier.id
  require action is an allowed logistics transition (D04)
  do NOT permit writing confirmed receipt / accepted quantities
```

Issue #37 rechecks the current Supplier role, active organization and profile, own invitation and RFQ deadline under the common RFQ write lock. Buyers see only submitted terms through their owning-organization Manager or Procurement Officer Project-member grants. A cancelled RFQ remains buyer history and is ineligible for downstream comparison or award. [Supplier Quotation contract](../design/SUPPLIER_QUOTATION_CONTRACT.md)

### 5.3 Buyer Project and sourcing checks

```text
CanIssueRFQ(principal, rfqId):
  require Procurement Officer role in the relevant buyer organization
  require required authority over RFQ.project_id
  require every RFQItemSource traces to APPROVED source MR in same Project
  require effective allocated quantity limits, compatible units/specifications
  require valid invited suppliers, allowed deadline and RFQ.currency_code
  require allowed issuance transition
  ATOMICALLY validate+claim allocations and issue RFQ, or roll back all changes
```

The **authorization decision and the transaction-sensitive business checks** are both mandatory, but authorization alone does not make a command valid. Draft RFQs hold proposed source lines without consuming approved demand; cancel only releases **effective** allocations when D02 permits. [APPROVED D02/D04]

### 5.4 Conversations and context links

- **[APPROVED]** `Conversation.context_type + context_id` is a *polymorphic logical reference*, not a native foreign key. Validate both target existence and consistency with `Conversation.project_id` in the backend.
- **[APPROVED]** A sender must be an active `ConversationParticipant`; being listed alone is insufficient when the referenced resource becomes inaccessible. Recheck context permission at send/read time.
- **[APPROVED]** The [Messaging MVP](../implementation/MESSAGING_MVP.md) hides the entire conversation and history from an actor who loses resource permission. Stored messages remain available to other eligible participants. An RFQ cancellation revokes Supplier access.

## 6. Endpoint enforcement pattern and safe API responses

Apply the same authorization behavior to **GET lists, GET details, POST commands, PATCH allowed fields, downloads, exports, search, dashboards, aggregates, autocomplete and notifications**.

```mermaid
sequenceDiagram
    participant C as Web / Mobile
    participant API as API Controller
    participant ID as Identity / Principal
    participant POL as Authorization Policy
    participant APP as Domain Application Service
    participant DB as Scoped Query + Transaction
    C->>API: Request and bearer/session credential
    API->>ID: Authenticate and resolve current account / roles
    ID-->>API: Trusted principal or reject
    API->>APP: Requested operation + principal
    APP->>POL: Authorize action AND resource context
    POL->>DB: Scoped ownership / membership check
    DB-->>POL: Allowed or opaque denial
    alt Authorized
      APP->>DB: Validate state + apply transaction / scoped read
      DB-->>APP: Authorized result
      APP-->>API: Redacted response DTO
      API-->>C: Success
    else Not authorized
      APP-->>API: Denial without sensitive details
      API-->>C: 401 / 403 / opaque 404
    end
```

| Situation | Proposed outcome | Disclosure rule |
|---|---|---|
| No or invalid credentials | `401 Unauthorized` | No record details; authentication challenge per chosen scheme |
| Valid identity but action forbidden by role | `403 Forbidden` | Only when existence/context disclosure itself is safe |
| Foreign Supplier's quotation/RFQ/PO or foreign buyer tenant data | Prefer **consistent opaque `404 Not Found`** | Do not confirm existence of restricted resources |
| Authorized role/resource, invalid transition or already confirmed receipt | `409 Conflict` | Include safe business error; avoid competitor data |
| Valid scope but invalid input/data constraints | `400` or `422` as fixed in eventual OpenAPI | Neutral field-level details only |
| Mutating operation racing another action | Atomic rollback; deterministic `409`/reconciliation | No double source claims or second confirmed receiving |
| Authorized list/dashboard with no permitted records | Empty result, not unauthorized total | Filter **before** pagination and aggregation |

**[PROPOSED]** Use stable safe codes such as `AUTH_REQUIRED`, `ACCESS_DENIED`, `RESOURCE_NOT_FOUND`, `INVALID_STATE`, `ALLOCATION_CONFLICT`, `ALREADY_CONFIRMED`; final error schema belongs to Step 4.3 OpenAPI refinement. Consistency matters more than the exact candidate label.

### 6.1 Mass assignment / DTO rules

- **[PROPOSED]** Use allowlisted writable fields; do not bind raw JSON objects into persistence entities.
- **[PROPOSED]** Derive `organizationId`, `supplierId`, approval actor, sender, receiver and decision time from server-trusted context.
- **[APPROVED D04]** Never expose generic unrestricted `PATCH {"status":"..."}` for business state transitions; use named application commands.
- **[PROPOSED]** Read models expose only fields relevant to that actor; Supplier RFQ DTO must not include another Supplier's quotations, buyer internal MR details, source allocations or confidential comparison data.
- **[PROPOSED]** Reject attempts to update `UserRole`, tenant IDs, PO supplier, approved MR content or confirmed receipt through ordinary domain update endpoints.

### 6.2 Exports, file access, search and side channels

- **[PROPOSED]** Download/export permissions must re-check the parent business object, even if a file was originally attached to an accessible resource.
- **[PROPOSED]** Avoid publicly guessable permanent attachment links. If signed URLs are adopted later, set minimal validity and resource-specific scope; physical attachment storage is not locked in this design.
- **[PROPOSED]** Search indices, pagination totals, faceted counts, error messages and analytics must apply the same tenant/supplier rules as detail routes.
- **[PROPOSED]** Logs/traces must not include password material, raw tokens, complete submitted quotations, supplier-private messages or full uploaded sensitive files.

## 7. Business security invariants: D01–D06

| Decision | Required security behavior | Enforcement location | Negative test |
|---|---|---|---|
| **D01 — MR immutability** | Site Engineer can edit eligible draft/returned request; no user can mutate approved items via normal endpoints | Role + Project + state + DB/TX | E/M/P attempts to edit approved MR → deny |
| **D02 — Controlled RFQ cancellation** | Only authorized P; cancel draft/unawarded issued RFQ; block any RFQ with any PO; preserve provenance | Role + RFQ Project + atomic PO check | P cancels RFQ with a PO → conflict; allocations unchanged |
| **D03 — Single RFQ currency** | Only authorized P sets pre-issue currency; reject mismatch and changes after issue; no FX | Role + RFQ state + financial validation | S submits quote in other currency → reject |
| **D04 — Core State Machines** | Authorize actor and named legal transition; don't accept arbitrary client status | Application/Domain + transaction | Supplier attempts PO issue or E approves MR → deny |
| **D05 — Single receipt confirmation** | E on authorized Project; no Supplier acceptance; one immutable receipt per DeliveryItem | Role + Delivery→PO→Project + atomic one-time check | Concurrent confirmations → one success only |
| **D06 — Strict Supplier access** | Invite/ownership/participation only, never blanket Project access | Role + Supplier organization + object-level policy | S reads competitor quotation or buyer Project → opaque denial |

**RFQ provenance rule:** only `RFQItemSource` stores RFQ-to-MaterialRequestItem provenance. No `RFQMaterialRequest` security shortcut or redundant table is introduced by this design. [APPROVED]

## 8. Platform administration, privilege escalation and auditing

### 8.1 Platform Administrator boundary

**[APPROVED]** UC-46–UC-52 authorize platform user/company accounts, roles/permissions, activation, settings, monitoring and system logs. The actor/module matrix displays some platform-monitoring/view cells, but does **not** establish unlimited read privileges over tenants' quotations, messages, RFQs or business documents.

**Default posture for this design [PROPOSED]:**

- System Administrator is **not** a silent superuser for all business records.
- No default ability to impersonate a construction company's Manager, Site Engineer, Procurement Officer or Supplier.
- No default ability to approve requests, award quotations, create POs or confirm receipt.
- Admin account/status changes and role assignments are narrow, validated and attributable.
- Platform monitoring should favor health, counts and sanitized metadata rather than confidential tenant record bodies.

**[OPEN] Security decision SEC-01:** If a support/emergency tenant-data access mechanism is desired, separately approve its purpose, actors, scope, approval, expiry, user notice, audit and revocation. **Do not implement it from the broad Step 2 “view” cells alone.**

### 8.2 Role and account modification

- **[PROPOSED]** Deny self-granting roles and cross-tenant role manipulation unless an explicitly approved admin policy permits them.
- **[APPROVED ADR-007]** Account/organization changes and password/role changes invalidate sessions under section 3.2 in the same committed transaction. This does not approve admin mutation routes. Minimal sanitized operational metadata remains subject to logging/retention policy.
- **[OPEN]** Policies for disabling a Supplier organization with ongoing POs, handling orphaned project members, super-admin recovery and sensitive role-assignment approvals.

### 8.3 Auditability without unauthorized schema changes

- **[APPROVED]** Step 3 defines `MaterialRequestDecision` history; confirmed receiving metadata must be immutable; procurement states require authorized transitions.
- **[PROPOSED]** Capture who/when/which record for account or role changes, RFQ issue/cancel, Supplier selection, PO issue, delivery confirmation and policy denials (minimal useful metadata).
- **[PROPOSED]** Separate security/audit logs from client-visible notifications, use strict administrative access and retention controls.
- **[OPEN]** Storage strategy, tamper resistance, retention period, request correlation IDs and whether a new persisted audit entity is required. The approved ERD currently has **30 entities, no generic `AuditLog`**.

## 9. Additional security design controls (implementation proposals)

These items support the approved authorization model but are **not claimed as approved infrastructure or implemented controls**.

| Area | Proposed safeguard | Decision dependency |
|---|---|---|
| Transport | HTTPS for deployed/shared use; local-network demo exceptions only when explicitly secured | Deployment View |
| API validation | Strict request DTO allowlists; size, type, bounds, UUID and decimal checks | API Contract/OpenAPI |
| Database | Parameterized queries, FKs, transaction boundaries, restricted service credentials | Database engine/ORM |
| Security headers/CORS | Allow only intended browser origins; configure cookies/CSRF only if adopted | Web hosting and token strategy |
| Credential protection | Safe password hashing, secret manager/env injection, rotations, no keys in Git | Tech stack/deployment |
| Rate limiting | Login/credential throttling, cost and request limits | Infrastructure choice |
| Uploads | MIME/content validation, size limits, safe storage, authorization on download | Whether optional files are included |
| Errors | Sanitized error taxonomy; no raw SQL/stack traces | API contract |
| Availability | Timeouts, bounded pagination and safe retry behavior | API/deployment |
| Concurrency | Atomic authorization + state validation in transaction-sensitive workflows | ORM/DB locking choice |
| Dependency security | Lock/pin dependencies, review vulnerabilities and prevent secret commits | CI/CD tooling |
| Monitoring | Alert on repeated auth denials, unexpected cross-tenant requests and admin changes | Audit/logging policy |
| Recovery | Database backup, restore testing, credential recovery and incident response | Deployment/operations |

**No public internet deployment should be treated as secure solely because these controls are documented.** Their implementation and validation remain separate tasks.

## 10. Threat scenarios and verification strategy

The following scenarios form an MVP-specific threat-based review, not a claim of a completed external security assessment.

| Threat | Example exploit attempt | Required defense |
|---|---|---|
| Broken object-level authorization (IDOR/BOLA) | S substitutes Supplier B's Quotation UUID | Scoped ownership check and opaque response |
| Broken function-level authorization | Engineer calls Manager-approval endpoint | Server RBAC + object/state policy |
| Cross-tenant traversal | Buyer A guesses Project ID belonging to Buyer B | Organization and Project scope checked server-side |
| Supplier-to-buyer privilege escalation | Invited S lists buyer Project Tasks | Invitation grants RFQ view only |
| Privilege escalation through roles | User modifies role/user ID in request | Allowlists and admin-only role-assignment policy |
| Mass assignment | POST receipt sets `receivedByUserId` or `acceptedBySupplier=true` | Server-derived actor and allowed fields |
| Competitor information leak | Search/report returns other Supplier prices or totals | Query-time scoping and projection minimization |
| State-machine bypass | Direct PATCH sets RFQ issued or MR approved | Command transition validation |
| Time-of-check/time-of-use race | Two concurrent RFQs source same demand | Atomic source allocation validation/locking |
| Receipt double submit | Simultaneous `confirm-receipt` calls | One-time confirmation in transaction |
| Unauthorized conversation join | S guesses conversation ID | Participant AND context permission |
| Token misuse after role change | Disabled user reuses existing access token | Account/status freshness/revocation scheme [OPEN] |
| Admin data overreach | A reads unrelated commercial quotation bodies | No default tenant business-content access |
| Stored script/content injection | Message content displayed unescaped on Web | Output encoding/content rendering policy |
| File metadata/data exposure | Public attachment URL bypasses PO permission | Short-lived scoped download or guarded API |

## 11. Security acceptance test matrix

The tests below are **requirements to implement**, not a blanket executed-results claim. Issue #11 backend authentication evidence is linked in section 3.2; business Project/procurement tests remain unimplemented. Distinguish `DENY` from valid business conflicts and check that the database remains unchanged on refusal. Use at least two buyer organizations, two Supplier organizations, two Projects, one dual-role buyer and one platform administrator in test fixtures.

| Test ID | Principal / scenario | Expected secure behavior | Source |
|---|---|---|---|
| SEC-001 | Anonymous reads protected Project | 401; no data | Step 4 baseline |
| SEC-002 | Disabled user with previously issued credential | Rejected on validation starting after committed identity-change/session revocation | ADR-007; exercised by Issue #11 API/store revocation tests |
| SEC-003 | Buyer A user reads Buyer B Project via guessed ID | Opaque deny, no metadata | Step 3 tenant rules |
| SEC-004 | E assigned to Project A reads restricted Project B MR | Denied | Step 2 role + Project scope |
| SEC-005 | E creates draft MR in authorized Project A | Eligible after validation | UC-14 |
| SEC-006 | E edits approved MR item quantity | Denied, no persisted change | D01 |
| SEC-007 | M approves eligible submitted MR in authorized Project | Authorized, decision record persisted | UC-07/D01 |
| SEC-008 | E tries MR approval using Manager route | Denied | Role matrix |
| SEC-009 | Dual M+P user issues RFQ from own Project | Eligible when domain rules satisfied | Multi-role + D02 |
| SEC-010 | Same dual-role user sources other Project's MR line | Denied; no allocation | RFQ-02/03 |
| SEC-011 | Two concurrent RFQ issues overallocate same approved demand | No double-allocation; losing operation rolled back | D02 |
| SEC-012 | P cancels eligible issued unawarded RFQ | Effective allocation released; history retained | D02 |
| SEC-013 | P cancels RFQ that has any PO | Conflict; allocations and PO unchanged | D02 |
| SEC-014 | S not invited to RFQ reads its detail | Opaque deny | D06 |
| SEC-015 | Invited S reads supplier-safe RFQ | Eligible, no competitor / buyer internal MR data | D06 |
| SEC-016 | Invited S lists buyer Project Tasks / memberships | Denied despite invitation | D06 |
| SEC-017 | S attempts to read another Supplier's Quotation | Opaque deny; no price leak | D06 |
| SEC-018 | Supplier changes `supplierId` in quote request to another S | Ignore/reject spoofed ownership; deny | D06 |
| SEC-019 | S submits valid own quotation within RFQ deadline | Eligible after validation | UC-38 |
| SEC-020 | S submits quote past deadline / in wrong currency | Rejected, no invalid commercial data | D03/D04 |
| SEC-021 | M compares buyer quotations | Read only; cannot award as M alone | Role matrix |
| SEC-022 | P selects supplier and creates valid supplier-specific PO | Eligible; exact one Supplier per PO | UC-30/31 |
| SEC-023 | S A reads S B PO / shipment | Opaque denial | D06 |
| SEC-024 | S updates own PO shipment allowed state | Eligible; cannot edit receipt | UC-41/D04 |
| SEC-025 | S attempts to confirm received/accepted quantities | Denied | UC-18/D05 |
| SEC-026 | Authorized E confirms DeliveryItem for first time | One immutable snapshot saved | D05 |
| SEC-027 | Concurrent repeat confirmation of same DeliveryItem | Exactly one success, one conflict; original unchanged | D05 |
| SEC-028 | E tries confirming DeliveryItem belonging to other Project | Denied | D05 + Project scope |
| SEC-029 | Nonparticipant sends message to authorized-looking conversation | Denied | MSG-02/03 |
| SEC-030 | Participant loses referenced resource permission | New sensitive operations denied per finalized revocation policy | MSG-03/D06 [OPEN detail] |
| SEC-031 | User reads/marks another user's Notification | Denied; no leaked target record | MSG-05/06 |
| SEC-032 | Supplier search or dashboard query counts competitor offers | No counts or rows disclosed | D06 |
| SEC-033 | A accesses buyer's private Quotation without approved exception | Denied | Admin boundary [OPEN] |
| SEC-034 | A changes user account/roles in approved scope | Authorized and auditable; no self-grant escalation | UC-46–49 |
| SEC-035 | Client tries unrestricted `PATCH status=APPROVED` | Route absent or command denied; state unchanged | D04 |
| SEC-036 | Malicious `organizationId`, `createdBy`, `receivedBy` fields in payload | Rejected/ignored safely; identity from server | API boundary |
| SEC-037 | File download with removed/foreign parent-resource permission | Denied | D06 / file policy [PROPOSED] |
| SEC-038 | Unauthorized page, search, export and aggregate queries | Tenant-/Supplier-scoped rows only | D06 |
| SEC-039 | API exception on invalid auth/resource | No stack trace, token or confidential details | Secure error policy |
| SEC-040 | Web and Mobile invoke equivalent eligible action | Identical backend authorization regardless of UI | Step 4 baseline |
| SEC-041 | Authenticated M/E/P/S reads the shared Material Catalog | Eligible global read; no organization-owned catalog partition is invented | SEC-08 |
| SEC-042 | M, E or S attempts to create/update a shared Material or MaterialCategory | Denied; no persisted change | SEC-08 |
| SEC-043 | A without P role attempts to manage the shared Material Catalog | Denied; System Administrator status grants no implicit catalog authority | SEC-08 |
| SEC-044 | P attempts to delete a Material or MaterialCategory in the MVP | Delete operation unavailable or denied; record remains | SEC-08 |
| SEC-045 | P attempts to change the meaning, category or unit of a Material referenced by a procurement operation | Denied under the separately reviewed safe-update contract; original reference semantics remain unchanged | SEC-08 |

### Test completion record (fill only after running tests)

| Environment / implementation commit | Test suite run | Passed | Failed | Blocked | Evidence link |
|---|---|---|---|---|---|
| Not implemented | Not run | — | — | 45 planned | — |

## 12. Open security decisions — do not silently close

| ID | Question | Required resolution before | Owner / suggested artifact |
|---|---|---|---|
| **SEC-01** | May platform admins access tenant commercial data for support? Under what audited, time-limited grant? | Admin implementation | Team/supervisor ADR |
| **SEC-02 — RESOLVED DESIGN** | PostgreSQL opaque sessions; Web cookie/Mobile bearer, expiry and committed revocation accepted 2026-10-24; backend implemented, client UI/storage separately scoped | Implement/verify [session contract](AUTHENTICATION_SESSION_CONTRACT.md) before demo | ADR-007 / Issue #11 |
| **SEC-03** | Exact domain state labels and actor-per-transition matrix for MR/RFQ/Quote/PO/Delivery? | State-changing endpoint coding | State-machine specification |
| **SEC-04** | What makes an RFQ invitation active/revoked, and what may a Supplier read after closure/cancel? | Supplier RFQ endpoints | API + D06 policy |
| **SEC-05 — RESOLVED DESIGN** | A user who loses resource permission loses all thread reads and writes. Eligible participants retain history. | Scoped messaging API | [Messaging MVP](../implementation/MESSAGING_MVP.md) |
| **SEC-06 — PARTIAL** | ADR-007 resolves session invalidation after identity changes. Role-assignment authority, admin recovery and disabled-organization ongoing-workflow policy remain OPEN | Affected admin/business operations, not reopening settled session choice | Authorization ADR / ADR-007 |
| **SEC-07** | Audit storage and retention without assuming a 31st entity; incident-log read permissions? | Logging and operational review | Deployment + schema ADR |
| **SEC-08 — RESOLVED / APPROVED** | Option A: one global shared `MaterialCategory` / `Material` catalog; authenticated M/E/P/S read; P alone creates/manages; M/E/S read-only; no implicit A authority; no MVP deletion; referenced-material semantics protected | EF/PostgreSQL, authorized JSON APIs, conditional PATCH, and both clients implement the [global catalog contract](../design/MATERIAL_CATALOG_DATABASE_CONTRACT.md). New Material FKs require fail-closed coverage and tests. [Issue #31](https://github.com/BuildPro-Team/BuildPro/issues/31) is closed for Material Catalog QA with automated-only MVP acceptance and human post-merge disposition; manual walkthroughs were not run, and the disposition does not confer retroactive pre-merge approval or Supplier acceptance. | Team decision confirmed by project owner 2026-10-25; Ahmad + Alaa agreement, with Alaa's agreement communicated privately outside GitHub; database contract approved by project owner 2026-10-25 |
| **SEC-09** | Requested edits versus modifications to draft/submitted quotations; post-deadline changes and amendments? | Supplier quotation coding | Quotation policy/ADR |
| **SEC-10** | Support for receiving correction, PO cancellation/amendments, exceptional roles? | Any exception endpoint | Domain policy review |
| **SEC-11 — RESOLVED FOR RECORD IMAGES** | Projects, materials, supplier products, organization logos and user avatars use private local files with one nullable image key per record. | [Record image storage](#record-image-storage-sec-11) | BuildPro image storage scope |
| **SEC-12 — PRODUCT POLICY APPROVED / TECHNICAL REVIEW PENDING** | Issue #22 approved Project scope. Issue #23 owner approved the exact Task operation, assignment, membership-removal and immutable-requirement policy in TM-01 through TM-18. [Project contract](../design/PROJECT_MANAGEMENT_CONTRACT.md), [Task contract](../design/TASK_MANAGEMENT_CONTRACT.md) | Project implementation exists. Task implementation has not begun; independent technical/security review and #31/#32 are mandatory gates. Supplier/Admin-only receive no Task access; E requirement writes are limited to create and quantity update on their own mutable assigned Task. | [Issue #23](https://github.com/BuildPro-Team/BuildPro/issues/23) |

Resolved rows record only their stated approved boundaries. The remaining questions are **not approvals** to add modules, columns, roles or business workflows beyond the controlled scope.

### Record image storage (SEC-11)

Set `ImageStorage__RootPath` to a dedicated private directory outside the application checkout and web roots, for example `D:\BuildProData\images` on Windows. The API accepts only D: storage on Windows and refuses symbolic links, junctions and broadly accessible directories. On Linux use a directory owned by the API account with mode `0700`. For container deployments mount this private host directory read/write into the API container and set the variable to its container path. The web container does not mount it.

Authorized clients read image status or bytes through `/api/v1/images`. Web writes require the session cookie and CSRF token. Android requests use the existing HTTPS bearer transport. Image responses are private and carry `Cache-Control: no-store`. Projects follow existing tenant and membership rules, with active-project writes by Managers. The shared material catalog is writable by Procurement Officers. Suppliers with an active profile edit their own product images and Procurement Officers read images for listings in the visible supplier directory. Organization logos are editable by platform administrators and readable by the organization and platform administrators. Users edit their own avatars. Avatar access is limited to the account, active members of its organization and platform administrators.

The API accepts JPEG and PNG up to 5 MiB and 4096 × 4096 pixels, fully decodes and re-encodes a still image without source metadata, then writes it atomically under a generated key. Replacements and removals require the current image revision with `If-Match`. The previous file is removed after a confirmed database commit. A rejected write discards its staged file. If a commit outcome is uncertain or cleanup fails, reconcile orphan files during maintenance with uploads stopped, using the five tables' current keys as the reference set. Bundled client art remains the fallback. Delivery attachments are outside this decision.

## 13. Reconciliation notes for earlier artifacts

1. **Step 2 Supplier “View Assigned Projects: Limited”** must not be interpreted as a buyer Project-list permission. Approved D06 grants explicit invited/owned resource access and narrow contextual display only. Amend `docs/ROLE_PERMISSION_MATRIX.md` and `docs/analysis/ACTOR_MODULE_MATRIX.md` wording before merging a final security baseline.
2. **Step 2 UC-25** describes creating an RFQ from one approved Material Request, while approved Step 3 allows **multiple approved Material Requests from the same Project**, sourced only through `RFQItemSource`. This file applies Step 3 without creating `RFQMaterialRequest`.
3. **Step 2 System Administrator module read symbols** do not settle tenant commercial data visibility; SEC-01 remains open.
4. **Multiple roles per user** are supported. Permission union does not override Project/supplier/context checks, and a single user's Manager and Procurement capabilities do not imply access to another buyer tenant.
5. **Receiving authority is not unresolved:** Step 2 UC-18 and D05 clearly authorize the Site Engineer, conditioned on the correct Project and DeliveryItem.
6. **Exact D04 state transitions** and submitted Quotation amendment behavior remain unresolved technical/business details. Example names in use cases are not final enum definitions.
7. **No new business entities:** role/resource relationships remain unchanged. ADR-007 explicitly approves one technical authentication_sessions table through a separate schema extension; it is not silently inserted into the 30-entity business ERD. Any further security/audit store still requires approval.
8. **SEC-08 shared-catalog boundary:** the global `MaterialCategory` / `Material` catalog is distinct from the separate `SupplierMaterial` feature. It introduces no organization ownership field or ERD change.

## 14. Architectural traceability checkpoint

| Design item | Source(s) |
|---|---|
| Five actors, fourteen functional modules, both clients | `docs/requirements/SCOPE_BASELINE.md`; `docs/analysis/MODULES.md` |
| Manager/Engineer/Procurement/Supplier permissions, multiple roles | `docs/ROLE_PERMISSION_MATRIX.md`; `docs/analysis/ACTOR_MODULE_MATRIX.md` |
| MR approval, Supplier quotes, PO and receiving use cases | `docs/analysis/USE_CASES.md` UC-07, UC-14, UC-18, UC-25, UC-30, UC-31, UC-38, UC-41 |
| Tenant/Project associations, Supplier/Quotation/PO/Delivery lineage | `docs/design/DOMAIN_MODEL.md`; `docs/design/ENTITY_RELATIONSHIPS.md` |
| Role and organization constraints, scoped message/notification reads | `docs/design/DATABASE_RULES_AND_CONSTRAINTS.md` §§4, 11, 15 |
| D01 immutable approved requests; D02 cancellation | `docs/design/DECISIONS.md` §§1–3 |
| D03 currency; D04 transitions; D05 receiving; D06 Supplier access | `docs/design/DECISIONS.md` §§1–3 |
| SEC-08 global shared Material Catalog roles and integrity boundary | Project-owner confirmation 2026-10-25; `docs/ROLE_PERMISSION_MATRIX.md`; `docs/analysis/ACTOR_MODULE_MATRIX.md`; GitHub Issue #12 |
| Client/backend trust boundary; admin scope open | `docs/architecture/SYSTEM_CONTEXT.md` §6 |
| Policy execution in API/Application/Domain layers | `docs/architecture/ARCHITECTURE_BASELINE.md` §§3–7; `CONTAINER_AND_COMPONENT_DESIGN.md` §7 |
| API resource families, error conventions and business commands | `docs/architecture/API_CONTRACT_PLAN.md` §§3–9 |

## 15. Engineering review gate — Step 4.4

**Review result at drafting:** **PASS WITH CONDITIONS (design consistency only)** — no implementation, approval or security test results are implied.

- [x] Distinguished approved Step 2–3 rules from proposed security implementation and open questions.
- [x] Covered five actors, multi-role handling, buyer organizations/Projects and Supplier-specific resource permissions.
- [x] Preserved D01–D06 and RFQ source-of-truth through `RFQItemSource`.
- [x] Specified backend enforcement independent of Web/Mobile presentation.
- [x] Addressed API reads/writes, queries, reporting, messaging, notifications and optional files.
- [x] Added ownership chains, threat scenarios, safe failures and planned negative/concurrency tests.
- [x] Preserved the business model; ADR-007 separately approves one technical session table. No AuditLog, RefreshToken, RFQMaterialRequest or new persisted role model is authorized.
- [ ] Team reviews the role matrix against the latest Step 2 documents and updates their ambiguous labels.
- [ ] Team/supervisor resolves **SEC-01** System Administrator's access to tenant business content.
- [x] SEC-02 session decision explicitly approved in ADR-007 on 2026-10-24; backend test evidence is recorded separately; no blanket penetration-test/business-authorization claim.
- [x] SEC-08 Option A approved on 2026-10-25: global shared catalog, M/E/P/S read, P-only management, no implicit A authority, referenced-material integrity guard and no deletion in the MVP; backend implementation and verification evidence through Milestone 4C is recorded in the source-of-truth and database contract, while human review and merge remain separate gates.
- [ ] Team resolves **SEC-03/04/05** and residual **SEC-06** before affected endpoints; Alaa independently reviews SEC-12 Task technical enforcement before Issue #23 implementation.
- [ ] Specific token/session, error DTO, attachment, audit and operational decisions recorded in `ARCHITECTURE_DECISIONS.md` as needed.
- [ ] All planned test scenarios are executed and verified against the chosen implementation; add evidence only after execution.
- [ ] Final architecture documents checked for consistent names, links, ownership paths and selected technologies before merge.

**Next Step 4 artifact:** `docs/architecture/DEPLOYMENT_VIEW.md` (Step 4.5), followed by `ARCHITECTURE_DECISIONS.md` (Step 4.6). The proposed architecture branch should not be merged as an *approved* baseline while material open security decisions remain unreviewed.
