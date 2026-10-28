# BuildPro — Container and Component Design

## 1. Purpose and architectural scope

Describe the **runtime containers** that make up BuildPro (C4 Level 2), the **internal components** of its single backend container (C4 Level 3), the responsibilities and ownership of its logical modules, dependency rules, transactional workflows and integration boundaries. This follows the system-context view in Step 4.1.

The term **C4 container** means an application or data store running as a distinct executable/data unit; it **does not require Docker**. The ten backend business modules below are **components/partitions inside one backend deployment**, not independent services.

Issue #26 adds optional concrete [Docker Compose packaging](../implementation/DOCKER_LOCAL_DEPLOYMENT.md) for the existing React static server/TLS proxy, one .NET API and one PostgreSQL 18 database. Flutter stays on the Android device. The one-shot migration tool is an operator process, not a business service. This preserves the C4/component boundaries below; [execution evidence](../implementation/DOCKER_INFRASTRUCTURE_REPORT.md) is separate from configuration presence.

### Design drivers

1. Support both a substantial **Web Application** and **Mobile Application** using one documented backend contract.
2. Preserve the 14 approved **functional modules** and five main business roles from Step 2.
3. Enforce tenant/project isolation, strict supplier-specific access, confidential quotations and server-controlled state changes.
4. Keep RFQ issuance, allocation accounting, PO issuance and receiving transactionally consistent with Step 3.
5. Remain runnable in a complete **local environment** for university evaluation, without a mandatory cloud vendor or optional notification provider.
6. Fit the two-person delivery scope without premature microservices, separate module databases or unnecessary infrastructure.

## 2. C4 Level 2 — Container view

```mermaid
flowchart TB
    U["Business users: Manager, Engineer, Procurement, Supplier, Admin"]

    subgraph BP["BuildPro system boundary"]
        WEB["Web Application<br/>Role-specific browser client"]
        MOBILE["Mobile Application<br/>Role-specific mobile client"]
        API["Backend API<br/>One modular monolith; authentication, use cases, business rules"]
        DB[("Relational Database<br/>One logical BuildPro data store")]
        WEB -->|"Authenticated REST requests"| API
        MOBILE -->|"Authenticated REST requests"| API
        API -->|"Transactional reads/writes; migrations"| DB
    end

    EMAIL["Optional email provider"]
    PUSH["Optional push provider"]
    FILES["Optional external file storage"]

    U -->|"Browser access"| WEB
    U -->|"Mobile access"| MOBILE
    API -.->|"Notification transport, if configured"| EMAIL
    API -.->|"Push transport, if configured"| PUSH
    API -.->|"Attachment adapter, if configured"| FILES
```

**Container contracts and ownership**

| C4 container | Responsibilities | Boundary/communication | Deployment expectation |
|---|---|---|---|
| Web Application | Responsive role-oriented user experience for eligible project, procurement, supplier and administrative workflows; forms, dashboards, navigation | Calls backend REST API; holds no database credentials and does not enforce authoritative business policy | Served/run locally; exact web framework unselected |
| Mobile Application | Mobile role-oriented workflows, including Site Engineer material requests and receiving and other eligible core operations | Same backend REST API and server-side rules; no direct database access | Runnable locally for evaluation; physical-device network configuration documented later |
| Backend API | Authentication entry, authorization, application orchestration, domain state transitions, transactions, resource filtering, messaging and notification coordination | Sole trusted application path to the database and optional providers | **One** backend deployment; framework unselected |
| Relational Database | Persistent records and relational integrity for the approved logical model | Only backend-controlled database connections; one logically shared DB with owned tables/queries | One locally runnable RDBMS; database engine unselected |

**Mandatory vs optional:** The in-app Messaging and Notification *functional modules* and core attachments/discrepancy records are not made optional by the dotted lines. The *external* email, push and file-storage providers are optional. If an external file provider is absent, attachment handling must follow a later documented local-storage decision (not implied to be already implemented).

### Trust boundaries at container level

- **TB-01:** Treat Web/Mobile traffic as untrusted input; authenticate and validate at the backend and recheck authorization in use-case operations.
- **TB-02:** Resolve actual organization, project, membership, supplier identity and invited/awarded record access server-side; never trust client-provided tenant or `status` alone.
- **TB-03:** Backend-to-database credentials are server-only; data access must apply ownership filters and integrity constraints.
- **TB-04:** Backend integrations get only necessary scoped data; provider failure must not silently reverse committed business transitions.
- **TB-05:** A System Administrator has account/operation duties, not implicit permission to inspect tenant quotations, messages or receiving data. Exceptional business-content access remains undecided.

## 3. C4 Level 3 — Backend component view

```mermaid
flowchart TB
    WEB["Web client"] --> API["API / Presentation<br/>Controllers, DTO validation, consistent responses"]
    MOBILE["Mobile client"] --> API

    subgraph MONO["Single BuildPro backend deployment"]
        API --> APP["Application layer<br/>Use cases, orchestration, transaction coordination"]
        APP --> POLICY["Authorization policies<br/>RBAC + organization/project/resource checks"]
        APP --> DOMAIN["Domain layer<br/>Entities, invariants, core state machines"]
        APP --> PORTS["Persistence/integration ports<br/>Module-owned interfaces"]
        INFRA["Infrastructure adapters<br/>DB access, migrations, notifications, files, logging"] -.->|"Implements ports"| PORTS
        INFRA -.->|"Persists domain state"| DOMAIN
    end

    INFRA --> DB[("BuildPro relational DB")]
    INFRA -.-> EXT["Optional external providers"]
```

**Dependency rule:** API → Application → Domain. Application depends on **interfaces** for persistence, notifications and files; Infrastructure supplies the implementations. Domain must not import API, database-specific repositories, web/mobile frameworks, or transport packages. Authorization policy is invoked by application use cases and checked again inside operations that can be invoked outside an ordinary HTTP controller.

### Responsibilities by layer

| Layer / component | May do | Must not do |
|---|---|---|
| API / Presentation | Parse requests, validate shape, authenticate request, translate application errors to HTTP, return authorized DTOs | Run sourcing/accounting rules in controllers; query tables directly; accept arbitrary status updates |
| Application services | Execute named use cases, call policy checks, coordinate module ports, run atomic business operations, initiate post-commit notifications | Depend directly on concrete ORM/transport; bypass module contracts |
| Domain | Hold entity invariants, calculation rules, eligibility and lifecycle/state-machine guards | Access HTTP request objects, issue DB queries or send push notifications |
| Infrastructure | Execute repository operations and migrations, enforce SQL constraints, persist transactional writes, handle local/provider adapters and technical logging | Decide who may approve a Material Request or see a competing supplier's quote |
| Reporting/query projections | Produce filtered dashboards and summaries from existing authorized business data | Create alternate authoritative procurement state or bypass row/resource-level authorization |

## 4. Business components — mapping the 14 Step 2 functions

The approved scope lists **14 user-facing functional modules**. The proposed backend modular monolith groups them into **10 logical component boundaries**. Grouping is a packaging design; it **does not remove** any Step 2 functionality.

| Backend boundary (proposed) | Step 2 functional module(s) covered | Principal responsibilities / authority | Domain entity ownership (logical) |
|---|---|---|---|
| **Identity & Organization** | Cross-cutting user/company/role support, including System Administration use cases | Identity and account state, organization membership, role assignments, permission lookup; platform administration subject to policy | `Organization`, `User`, `Role`, `UserRole` |
| **Project & Task** | 1. Project Management; 2. Task Management | Project ownership/member assignment; tasks and required materials | `Project`, `ProjectMember`, `Task`, `TaskMaterialRequirement` |
| **Material & Supplier Catalog** | 3. Material Management; 4. Supplier Store / Catalog | Shared material classification; supplier profile and own listings | `MaterialCategory`, `Material`, `Supplier`, `SupplierMaterial` |
| **Material Request & Approval** | 5. Material Request Management; 6. Approval Workflow | Draft/edit/submit request, Manager decision history, approved request immutability | `MaterialRequest`, `MaterialRequestItem`, `MaterialRequestDecision` |
| **RFQ & Sourcing** | 7. RFQ Management | Create/project-scope RFQs, approved source allocations, issue/cancel, supplier invitations | `RFQ`, `RFQItem`, `RFQItemSource`, `RFQSupplier` |
| **Quotations & Awards** | 8. Supplier Quotation Management; 9. Quotation Comparison | Supplier-owned quote submission, deadline guards, confidential quote reads, comparison/award recommendation for PO creation | `Quotation`, `QuotationItem`; **award is an authorized use case, not a new stored entity** |
| **Purchase Orders** | 10. Purchase Order Management | Issue POs from eligible quotations; supplier-specific orders; prevent over-ordering | `PurchaseOrder`, `PurchaseOrderItem` |
| **Delivery & Receiving** | 11. Delivery and Receiving Management | Supplier shipment updates; Site Engineer receipt confirmation; separate discrepancy tracking | `Delivery`, `DeliveryItem`, `DeliveryDiscrepancy` |
| **Messaging & Notifications** | 12. Messaging System; 13. Notification System | Authorized contextual conversations; participant checks; in-app recipient notifications | `Conversation`, `ConversationParticipant`, `Message`, `Notification` |
| **Dashboards & Reporting** | 14. Dashboards and Monitoring | Role/record-scoped projections from other modules; no independent procurement decisions | **No new entity in the approved 30-entity ERD** |

**Coverage:** All **30** existing logical entities are assigned a single proposed owning component. No `RFQMaterialRequest`, `MaterialRequestRevision`, `AuditLog`, outbox table, payment table or other persistent entity is silently added here. Any later persistent entity needs a separate Step 3 model change/approval.

**Clarifications:** `Supplier` is linked to a supplier `Organization` in the logical model. `Quotation` stores its `rfq_id` and `supplier_id` and must be checked against `RFQSupplier`; `PurchaseOrder` owns its quote/supplier/RFQ lineage; `Delivery` belongs to a PO. An RFQ is always scoped to exactly **one Project**, while sourcing may combine multiple approved requests **within that Project**.

## 5. Module boundaries and allowed communication

### 5.1 Primary dependency/interaction map

```mermaid
flowchart LR
    ID["Identity & Organization"]
    PROJ["Project & Task"]
    CAT["Material & Supplier Catalog"]
    MR["Material Request & Approval"]
    RFQ["RFQ & Sourcing"]
    QUOTE["Quotations & Awards"]
    PO["Purchase Orders"]
    DEL["Delivery & Receiving"]
    MSG["Messaging & Notifications"]
    REPORT["Dashboards & Reporting"]

    PROJ -->|"project/member checks"| ID
    MR -->|"project/task context"| PROJ
    MR -->|"material lookups"| CAT
    RFQ -->|"approved request eligibility"| MR
    RFQ -->|"project validation"| PROJ
    RFQ -->|"invited supplier identity"| CAT
    QUOTE -->|"RFQ invitation / deadline / currency"| RFQ
    QUOTE -->|"supplier ownership"| CAT
    PO -->|"selected offer / quoted quantities"| QUOTE
    PO -->|"RFQ project/currency"| RFQ
    DEL -->|"PO lineage / open quantities"| PO
    MSG -->|"business-context access checks"| RFQ
    MSG -->|"PO / delivery context checks"| PO
    REPORT -.->|"authorized read projections"| PROJ
    REPORT -.->|"authorized read projections"| RFQ
    REPORT -.->|"authorized read projections"| PO
    REPORT -.->|"authorized read projections"| DEL
```

**Reading the arrows:** These are proposed **application contract calls/validated data dependencies**, not direct database links or mandatory synchronous HTTP hops. The diagram is intentionally a **partial primary-interaction view**, not a claim to enumerate every authorization/query relationship. Shared identity policy applies to **all** modules even if an arrow is omitted for readability. Conversations may additionally reference a Project, Quotation or Delivery and require context-specific validation.

### 5.2 Module contract rules

1. **Ownership:** Each module owns the write logic for its entities and publishes narrow application contracts (e.g., `GetApprovedRequestItemForSourcing`, `VerifySupplierRFQInvitation`, `GetPOFulfillmentBalance`). These are **illustrative contract names**, not committed code signatures.
2. **No direct foreign writes:** Modules must not mutate tables owned by other modules through their own repositories. Use authorized application services or a coordinating use case.
3. **Cross-module reads:** Prefer published read interfaces or explicitly controlled read projections; a common database does **not** grant blanket SQL/table access at the application boundary.
4. **Transactions:** Cross-module coordination may share one database transaction inside the same process where required by Step 3 integrity rules. Do not replace needed atomic operations with eventual consistency merely to imitate microservices.
5. **State change:** Command/use-case methods such as `ApproveMaterialRequest`, `IssueRFQ`, `SubmitQuotation`, `IssuePurchaseOrder`, `ConfirmDeliveryItemReceipt` implement actor and state guards. Direct generic `PATCH status` is not an approved interface.
6. **Events/notifications:** Domain events/internal post-commit signals may decouple notification composition from business actions. A message broker, outbox table, background worker and retry model are **not yet selected**.
7. **DTOs:** Web and Mobile use task-specific DTOs; module-internal entity/repository types do not become a public API contract. Filtering applies **before** response projection, not only after serialization.

### 5.3 Illustrative interfaces (proposed, not executable API specifications)

| Owning component | Example public application contract | Callers / guard |
|---|---|---|
| Identity & Organization | `AuthorizeActorForAction(actor, resource, action)` | Every sensitive use case; resolves actual role/org/resource |
| Project & Task | `AssertProjectMembership(user, project)` | MR, RFQ, receiving and other buyer-side use cases |
| Material Request & Approval | `GetApprovedSourceItems(project, itemIds)` | RFQ; only approved requests of same project |
| RFQ & Sourcing | `IssueRFQ(rfqId)`, `CancelRFQ(rfqId)` | Procurement; guards, effective allocation and PO-existence checks |
| RFQ & Sourcing | `VerifyInvitation(supplierId, rfqId)` | Quotation submission and supplier RFQ read |
| Quotations & Awards | `GetEligibleQuotationForPO(quotationId, lines)` | Purchase Orders; quote supplier/RFQ/quantity and status checks |
| Purchase Orders | `IssueSupplierPO(quotationId, selectedLines)` | Procurement; selected award guard; single supplier, currency inheritance |
| Delivery & Receiving | `ConfirmDeliveryItemReceipt(deliveryItemId, quantities, discrepancies)` | Authorized Site Engineer; one-time immutable receipt |
| Messaging & Notifications | `PostContextMessage(conversationId, message)` | Active participant + linked resource permissions |
| Dashboards & Reporting | `GetRoleScopedDashboard(actor, filters)` | Authenticated permitted user; filtered business projections |

## 6. Critical application and transaction flows

### 6.1 Submit/approve a Material Request (D01)

- Site Engineer verifies assignment to the owning Project, creates/edits its **draft** Material Request and submits it through a named application command.
- Material Request & Approval validates positive quantities, material identities and an eligible state before submission.
- Manager approval/rejection/modification request is **another guarded command** and persists decision history.
- After `APPROVED`, the business fields and request lines are **immutable**; additional demand requires another request and approval. Exact enum codes and full transition edges await the state-machine review.

### 6.2 Issue an RFQ across multiple approved requests (D02, D03, D04)

```mermaid
sequenceDiagram
    participant C as Web / Mobile
    participant A as Backend API
    participant S as RFQ Application Service
    participant P as Authorization Policy
    participant MR as Approved-Request Contract
    participant DB as Shared DB transaction
    participant N as Notification Coordinator

    C->>A: Issue RFQ command (rfqId)
    A->>S: IssueRFQ(actor, rfqId)
    S->>P: Check procurement role + Project access
    P-->>S: Authorized / deny
    S->>DB: Begin transaction / acquire concurrency protection
    S->>MR: Check approved source items and same-Project membership
    MR-->>S: Eligible source quantities / deny
    S->>DB: Check effective allocations, balances, invitations, deadline, currency
    alt All business guards pass
        S->>DB: Persist issuance + effective source allocation + invitation state
        DB-->>S: Commit
        S-->>A: Issued
        A-->>C: Success
        S-->>N: Post-commit in-app notification intent
    else Guard fails or concurrent conflict
        S->>DB: Roll back transaction
        S-->>A: Domain/authorization/conflict error
        A-->>C: Safe error response
    end
```

The sequence is an **illustrative application interaction**, not a finalized locking/notification implementation. Draft allocations do **not** consume effective demand. When issuing an RFQ, all its source `MaterialRequestItem` records must be `APPROVED` and within the same Project; `RFQItemSource` is the **only** stored source junction. Enforce quantity bounds and simultaneous issues atomically. RFQ has exactly one currency (`RFQ.currency_code`) frozen on issue, inherited by quotations and POs; there is **no currency conversion** in MVP. Notify only after successful business commit; durable delivery/retry mechanics remain a later ADR.

**Cancellation:** RFQ & Sourcing may cancel a Draft or eligible Issued RFQ **only if no PO exists**. Preserve `RFQItemSource` history but remove the canceled RFQ's contribution to effective allocation totals transactionally. This requires cross-module **PO-existence validation** under appropriate concurrency protection; ordinary deletion/clearing source rows is forbidden.

### 6.3 Supplier quotation and award → Purchase Order (D03, D06)

- A Supplier's request to read an RFQ must validate **Supplier organization identity** and the specific active `RFQSupplier` invitation; no buyer Project listing follows from that invitation.
- Quotations & Awards verifies the same supplier/RFQ relation, open submission deadline, quote status, lines and currency. Read queries are **supplier-scoped**; competing quotations are never returned in a supplier response.
- Procurement Officer (with relevant buyer project authorization) compares eligible quotations and selects specific offered lines/quantities. Selection alone does not introduce a new `Award` table; materialized order lines trace through `PurchaseOrderItem → QuotationItem`.
- Purchase Orders validates selected quotation lineage and outstanding award/ordered quantities **inside a transaction** and creates one PO per supplier; a single RFQ may generate more than one supplier PO. No second Manager approval after the approved source demand.
- A submitted quote amendment, PO cancellation or previously issued award reversal must **not be invented** as an enabled flow while the relevant policy remains open.

### 6.4 Supplier delivery → site receiving (D05)

```mermaid
sequenceDiagram
    participant SUP as Supplier client
    participant API as Backend API
    participant DEL as Delivery & Receiving Service
    participant AUTH as Resource Authorization
    participant DB as Shared DB transaction
    participant SITE as Site Engineer client

    SUP->>API: Update permitted shipment status
    API->>AUTH: Verify supplier owns PO-linked Delivery
    AUTH-->>API: Allow / deny
    API->>DEL: Apply guarded shipping transition
    DEL->>DB: Persist shipment state and shipped quantities
    DB-->>DEL: Commit
    SITE->>API: Confirm DeliveryItem receipt + discrepancies
    API->>DEL: ConfirmDeliveryItemReceipt(actor, item, quantities)
    DEL->>AUTH: Verify receiving permission / Project access
    AUTH-->>DEL: Allow / deny
    DEL->>DB: Atomic one-time confirmation + quantity checks + discrepancy records
    alt Valid first confirmation
        DB-->>DEL: Commit
        DEL-->>API: Confirmed
    else Already confirmed / invalid balance / unauthorized
        DB-->>DEL: Reject or roll back
        DEL-->>API: Safe error
    end
```

**Quantities stay distinct:** ordered, shipped, physically received and accepted. `accepted_quantity` must not exceed `received_quantity`, and cumulative accepted quantities must not exceed permitted PO balance. A confirmed `DeliveryItem` receipt snapshot (quantities/receiver/timestamp) is immutable; another shipment becomes a new `Delivery`/`DeliveryItem`, not a second receiving update. Record discrepancies without automatically counting rejected/damaged units as accepted.

### 6.5 Messaging, notifications and reporting

- Messaging checks `ConversationParticipant` **and** the referenced business context permission. The `Conversation.context_type + context_id` pair is a **logical polymorphic reference, not a database foreign key**; validate referenced record existence/project/context in application code.
- Supplier participation in an RFQ conversation never implies access to other project conversations or another supplier's quotations.
- Notifications belong to individual recipient users; opening a related record still requires an independent resource authorization check. In-app alerts can be stored without email/push providers.
- Dashboards are **read-only filtered projections** of authorized records, not a new shadow system of financial or procurement truth. System Administrator platform metrics do not by themselves authorize reading business content.

## 7. Security and authorization placement

| Concern | Enforcement point | Required negative case |
|---|---|---|
| Multi-role user | Identity claims/role lookup plus application-level effective permission check | Role alone cannot override Project/record restrictions |
| Buyer organization isolation | Application policy + tenant-scoped repository queries | User from Organization A cannot query Organization B Project by ID |
| Project membership | Project & Task policy + resource checking in every use case | Site Engineer outside Project cannot request or receive |
| Supplier isolation (D06) | RFQ invitation, Supplier → Quotation/PO/Delivery ownership and conversation policy | Invited Supplier A cannot view Supplier B quotations or all Project data |
| Workflow lifecycle (D01/D04) | Domain guards + application commands + DB integrity | Approved request cannot be edited; illegal state transition rejected |
| One-time receiving (D05) | Application transaction/concurrency control and receipt consistency constraints | Two confirmations of one DeliveryItem cannot both succeed |
| Platform administration | Narrow admin capabilities; audit operational actions | Platform Admin does not automatically acquire tenant purchasing privileges |
| Optional integrations | Server-side adapter with scoped content/secrets | File URL or notification reference cannot bypass record permissions |

**Authorization principle:** UI hiding is convenience only; every read/write and data export/filter must enforce resource policy server-side. Error responses must avoid revealing competitors' records. Exact role/transition tables and exception behavior are specified in Step 4.4 and Step 4.3, respectively.

## 8. Persistence, consistency and operational design

1. **One relational database** for the modular monolith; the existing **30 logical entities** remain the authoritative Step 3 model. This design does not specify a physical schema, migration code, partitioning or a selected RDBMS.
2. **One owner per entity** at the application/module layer; schema-level FKs enforce valid references. Module boundaries are logical and do not require a separate schema/database for each module.
3. **Atomic write transactions** for RFQ issue/cancel and source quantities, eligible quotation submission, order issuance and receiving confirmation. Choose actual locking/isolation/optimistic concurrency techniques after selecting the persistence stack.
4. **Repeatability and concurrency:** guarded commands should detect duplicate delivery receipt, over-allocation, duplicate eligible active quotations where constrained, and over-ordering. Idempotency strategy for retries remains a design decision.
5. **Notifications:** business commit must not fail due only to email/push delivery. A post-commit signal is a proposal; a reliable outbox/worker could require new persisted schema and **must be approved before addition**. In-app notifications must remain part of the MVP.
6. **Files:** discrepancy `attachment_url` is in the logical model. Access control and storage choice must be designed before enabling file attachments. A direct public URL to sensitive supplier/business files is not approved by this document.
7. **Observability:** technical request/error logs are distinct from business audit history. The 30-entity ERD does **not** include a generic `AuditLog`; before implementing formal audit persistence, decide whether existing decision/status metadata are enough or update Step 3 explicitly.
8. **Migrations and startup:** repository-backed migrations and a reproducible local setup are expected, but CLI, Docker Compose, cloud hosting and exact environment-variable names are not chosen.
9. **No direct client DB access.** Local physical mobile testing needs an authorized network route to the backend; its concrete setup is handled in `DEPLOYMENT_VIEW.md`.

## 9. Boundary verification — architecture review scenarios

| Scenario | Expected architectural behavior | Source |
|---|---|---|
| One RFQ sources two approved requests from **same Project** | Allow if quantities, state and other guards pass; only `RFQItemSource` persists provenance | Step 3 domain + D02 |
| RFQ sources a request from a **different Project** | Reject before issue; no partial effective allocation | Step 3 domain/rules |
| Two officers issue RFQs for the **same last quantity** | At most the valid available allocation commits | Step 3 DB rules, D02 |
| Cancel RFQ **without PO** | Preserve history; release effective allocation in transaction | D02 |
| Cancel RFQ **with any PO** | Reject ordinary RFQ cancellation | D02 |
| Supplier A requests Supplier B's quotation | Deny without confidential data leak | D06 |
| Supplier invited to RFQ requests entire buyer Project | Deny without Project membership | D06 |
| Site Engineer tries to update approved MR | Reject regardless of UI | D01 |
| Supplier tries to confirm on-site receipt | Deny; Site Engineer is authorized receiving actor | Step 2 roles + D05 |
| Two clients confirm the **same DeliveryItem** | One confirmation at most; snapshot immutable | D05 |
| Quote or PO uses currency different from RFQ | Reject; no automatic FX | D03 |
| Web and Mobile invoke equivalent eligible use cases | Same authorization, state and quantity rules enforced at shared backend | Step 2 platforms + Step 4 baseline |
| Optional email transport fails | Committed business action stays committed; in-app notification policy still applies | Step 4 baseline |

These are **design acceptance scenarios**, not evidence that tests have run.

## 10. Explicit open decisions and non-assumptions

| ID | Open item | Action / target artifact |
|---|---|---|
| O-01 | Backend framework, web/mobile frameworks and DB engine | Evaluate and record ADRs in `ARCHITECTURE_DECISIONS.md` |
| O-02 | Exact statuses, transition edges, actor guards | Finalize Step 3 D04 vocabulary and document in security/API specifications before coding |
| O-03 | Platform Admin visibility into tenant records | Explicitly approve least-privilege support/administration policy in `SECURITY_AND_AUTHORIZATION.md` |
| O-04 | API error model, auth/token lifecycle, resource IDs, idempotency, pagination | Specify in `API_CONTRACT_PLAN.md` |
| O-05 | SQL decimal precision/rounding, isolation, indexes, migrations | Database/technology implementation decision consistent with Step 3 |
| O-06 | Durable notifications, retry strategy, push/email providers and optional attachment storage | ADR and deployment/integration design; do not silently add persistent entities |
| O-07 | Post-issue quotation changes, PO cancellation, confirmed receiving correction workflow | Business policy/scope review; not supported merely by these diagrams |
| O-08 | Stale Step 2 wording about single-request RFQ and supplier Project visibility | Reconcile in separate documentation change (keep approved D01–D06) |
| O-09 | `SYSTEM_CONTEXT.md` and overall architecture team/supervisor approval | Obtain explicit review; do not claim final approval |
| O-10 | Web/Mobile exact screen allocation, authentication UX, on-device offline behavior | Future UX/API planning; offline-first is **not** established by the scope |

## 11. Architectural traceability checkpoint

| Design concern | Source-of-truth reference | Implementation design consequence |
|---|---|---|
| Five roles, Web + Mobile, 14 functions | Step 2 `SCOPE_BASELINE.md`, `MODULES.md`, `USE_CASES.md` | Preserve actor capabilities across both client channels |
| Multi-role accounts | Step 2 `ROLE_PERMISSION_MATRIX.md`; Step 3 identity model | Multiple roles allowed; resource grants remain separate |
| One-Project RFQ, derived source link | Step 3 `DOMAIN_MODEL.md`, `ENTITY_RELATIONSHIPS.md`, `ERD.puml` | RFQ & Sourcing owns `RFQItemSource`; no header `RFQMaterialRequest` |
| D01 Approved MR immutability | `docs/design/DECISIONS.md` | Material Request & Approval guards edits and decisions |
| D02 Controlled cancellation/allocation | `docs/design/DECISIONS.md`; `DATABASE_RULES_AND_CONSTRAINTS.md` | RFQ issue/cancel transaction and PO existence coordination |
| D03 One currency per RFQ | `docs/design/DECISIONS.md`, `ERD.puml` | RFQ currency inherited by quote/order; no FX |
| D04 Backend state machines | `docs/design/DECISIONS.md` | Command-specific transition guards; exact labels pending |
| D05 Single confirmed receipt | `docs/design/DECISIONS.md`, `ERD.puml` | One guarded atomic receipt snapshot per DeliveryItem |
| D06 Strict supplier resource authorization | `docs/design/DECISIONS.md`; Step 4 `SYSTEM_CONTEXT.md` | Invitation/ownership/context checks for every supplier resource |
| Modular monolith / local run / optional providers | Step 4 `ARCHITECTURE_BASELINE.md` | One backend + relational DB; providers only via adapters |

## 12. Review gate — Step 4.2

- [x] C4 **Level 2** clearly identifies Web, Mobile, one Backend API and one relational data store.
- [x] C4 **Level 3** decomposes the backend by architectural layers and module responsibility.
- [x] All **14** Step 2 functional modules are retained in ten **logical** backend boundaries.
- [x] All **30** Step 3 entities have an explicit logical owner; no unsupported entity silently added.
- [x] D01–D06 are mapped to use cases, component guards, transactions and negative checks.
- [x] Supplier confidentiality and organization/resource trust boundaries are explicit.
- [x] Framework, RDBMS, message delivery infrastructure and hosting remain undecided.
- [ ] Confirm package/contracts approach and assess component dependency arrows with both developers.
- [ ] Reconcile identified Step 2/Step 3 documentation drift through controlled edits.
- [ ] Review unresolved policy/technical items O-01–O-10 and record approved ADRs.
- [ ] Obtain team/supervisor approval before treating Step 4.2 as final or merging the architecture branch.

**Disposition:** **PROPOSED — PASS WITH CONDITIONS** for consistency against the supplied source documents; no implementation or formal sign-off is asserted.

**Next artifact:** **Step 4.3 — `docs/architecture/API_CONTRACT_PLAN.md`**, then `SECURITY_AND_AUTHORIZATION.md`, `DEPLOYMENT_VIEW.md` and `ARCHITECTURE_DECISIONS.md` according to the Step 4 roadmap.
