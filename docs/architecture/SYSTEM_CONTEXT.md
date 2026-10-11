# BuildPro — System Context

**Stage:** Step 4.1 — System Architecture  
**Status:** Source-aligned draft — Step 2 and Step 3 cross-check completed; team/supervisor approval pending  
**System of interest:** BuildPro B2B construction project coordination, procurement, and material supply platform  
**Architecture input:** `docs/architecture/ARCHITECTURE_BASELINE.md` (proposed)  
**Requirements and analysis inputs:** `docs/requirements/SCOPE_BASELINE.md`, `docs/ROLE_PERMISSION_MATRIX.md`, `docs/analysis/ACTOR_MODULE_MATRIX.md`, `docs/analysis/MODULES.md`, `docs/analysis/USE_CASES.md`  
**Domain and decision inputs:** `docs/design/DOMAIN_MODEL.md`, `docs/design/ENTITY_RELATIONSHIPS.md`, `docs/design/ERD.puml`, `docs/design/DATA_DICTIONARY.md`, `docs/design/DATABASE_RULES_AND_CONSTRAINTS.md`, `docs/design/DECISIONS.md`, and `docs/DECISIONS.md`  
**Review date:** 2026-10-10

> **Interpretation rule:** The Step 2 documents establish users, modules, and use cases. Explicitly approved Step 3.7 policies refine their business semantics when earlier Step 2 examples are narrower or inconsistent. The architecture and technology choices in Step 4 remain *proposed*, not adopted. Any genuine unresolved contradiction is recorded in Section 10; this file does not silently add new authorization permissions or workflows.

## 1. Objective and viewpoint

Explain **who interacts with BuildPro**, **what those people need from it**, **which optional external systems may be involved**, and **what security and organization boundaries those interactions cross**.

This is a **C4 Level 1 — System Context** view. It intentionally does not describe backend components, frameworks, database tables, cloud deployment, or API endpoints. Those belong to Steps 4.2–4.6.

## 2. System of interest and scope

BuildPro is one multi-organization B2B software platform for construction companies and their authorized material suppliers. It covers project and task coordination, construction materials and supplier listings, material requests and Manager approval, RFQs and supplier quotations, quotation comparison and supplier selection, purchase orders, deliveries and site receiving, messaging, notifications, and role-based dashboards.

Both **Web Application** and **Mobile Application** are supported entry channels to the same BuildPro business system and its backend-enforced rules. Neither is a separate procurement authority; the Web Application is not an administrator-only interface. Actual page/screen allocation and platform parity are detailed in subsequent design artifacts.

### In-scope business capabilities (Step 2)

1. Project Management and Task Management.
2. Material Management and Supplier Store / Catalog.
3. Material Request Management and Approval Workflow.
4. RFQ Management, Supplier Quotation Management, and Quotation Comparison.
5. Purchase Order Management; Delivery and Receiving Management.
6. Messaging, Notifications, Dashboards and Monitoring.

The approved Step 2 baseline enumerates **14 modules**. The Step 4 architecture baseline groups some of these into broader logical backend boundaries; that grouping **does not remove** an approved functional module.

### Boundary principles

- BuildPro owns application workflows, authorization decisions, business records, and the rules for changing record states.
- Its browser and mobile clients are untrusted entry points. The backend is the authority for permissions and business invariants.
- An external supplier remains a separate organization; an invitation or PO grants access only to the corresponding permitted resources.
- Local end-to-end execution is required for evaluation. Hosted infrastructure, Docker, and particular integration providers are not committed by this context view.
- Payment processing, bank connectivity, third-party ERP, carrier APIs, and maps are **not** assumed to be part of the approved MVP.

## 3. People, roles, and goals

The five actors below come from `SCOPE_BASELINE.md`, `ACTOR_MODULE_MATRIX.md`, and `USE_CASES.md`. A **role is not a separate account type**: `ROLE_PERMISSION_MATRIX.md` and the Step 3 model permit multiple roles for a user; effective access must still be restricted by organization, project, record, and workflow state.

| Person / role | Main interaction with BuildPro | Explicit boundaries |
|---|---|---|
| **Project / Company Manager** | Creates/manages Projects and Tasks, manages project members, reviews/approves/rejects/returns Material Requests, monitors authorized RFQs, quotes, POs, deliveries, and reports | Manager reviews procurement but **does not** choose suppliers, create RFQs/POs, submit quotations, or confirm receiving merely because of Manager role |
| **Site Engineer** | Views assigned projects/tasks, creates/edits draft Material Requests, monitors request status, receives materials, records partial quantities, and reports delivery discrepancies | Project assignment and receiving authorization are required; cannot approve requests or manage supplier quotations |
| **Procurement Officer** | Manages procurement-side materials/supplier information, creates and issues project-scoped RFQs, invites suppliers, reviews/compares quotations, selects supplier awards, creates POs, and monitors delivery | Authorized project/organization records only; final supplier selection **does not** require a second Manager approval after Material Request approval; site receiving remains a Site Engineer action |
| **Supplier** | Maintains its own supplier profile/listings, views explicitly invited RFQs, submits/updates its own eligible quotations, views its own POs, updates permitted shipping/delivery statuses, and communicates in authorized conversations | Supplier organization + exact resource check; **no general buyer Project/Material Request access**, no competitors' quotations, no on-site receiving |
| **System Administrator** | Manages user and company accounts, system roles, activation/deactivation, settings, platform monitoring, and logs | Not a procurement actor by default. Step 2's broad monitoring labels **do not establish unrestricted access to tenant commercial data**; any exceptional visibility requires an explicit security decision |

**Cross-check:** Project/Task and business role duties are supported by `docs/analysis/USE_CASES.md` (UC-01–UC-52), `docs/ROLE_PERMISSION_MATRIX.md`, and `docs/analysis/ACTOR_MODULE_MATRIX.md`. Supplier object-level boundaries and confirmation ownership are refined by approved decisions D05 and D06 in `docs/design/DECISIONS.md`.

## 4. C4 Level 1 — System context diagram

```mermaid
flowchart LR
    subgraph PEOPLE["People — outside the software system"]
        MANAGER["Project / Company Manager"]
        ENGINEER["Site Engineer"]
        PROCUREMENT["Procurement Officer"]
        SUPPLIER["Supplier"]
        ADMIN["System Administrator"]
    end

    subgraph SYSTEM["BuildPro system boundary"]
        BUILDPRO["BuildPro Platform<br/>Construction coordination + procurement<br/>Web and Mobile access"]
    end

    subgraph OPTIONAL["Optional external systems — not selected"]
        EMAIL["Email delivery provider"]
        PUSH["Mobile push provider"]
        STORAGE["File / object storage provider"]
    end

    MANAGER -->|"Manage projects and tasks; decide material requests; monitor procurement"| BUILDPRO
    ENGINEER -->|"Manage assigned tasks and material requests; confirm site receiving"| BUILDPRO
    PROCUREMENT -->|"Issue RFQs; compare quotations; award suppliers; create POs"| BUILDPRO
    SUPPLIER -->|"Manage own listings; respond to invitations; update permitted deliveries"| BUILDPRO
    ADMIN -->|"Manage accounts, roles, settings, platform operations"| BUILDPRO

    BUILDPRO -.->|"Deliver notification emails if configured"| EMAIL
    BUILDPRO -.->|"Deliver push notifications if configured"| PUSH
    BUILDPRO -.->|"Store/retrieve authorized attachments if configured"| STORAGE
```

**Diagram semantics:** BuildPro is **one software system** (the system of interest); the five human roles are *outside* that software boundary. Web and Mobile are supported **access channels**, not external vendors or separate authoritative systems. External providers are deliberately shown as dashed, optional interactions. No provider or technology has been selected. Identity checks, database, backend, and internal modules are excluded from this Level 1 diagram and will be represented in the container/component view.

## 5. External relationship inventory

| Relationship | Information / business interaction | Classification |
|---|---|---|
| Manager ↔ BuildPro | Projects/tasks, material request decisions, procurement monitoring | Required business role |
| Site Engineer ↔ BuildPro | Assigned work, requests, partial deliveries, confirmed receipt/discrepancy information | Required business role |
| Procurement Officer ↔ BuildPro | Approved demand, RFQs, supplier invitations, quotations, supplier awards, purchase orders | Required business role |
| Supplier ↔ BuildPro | Own listings, invited RFQs, own offers, awarded POs, linked deliveries, authorized messages | Required business role; resource-scoped |
| System Administrator ↔ BuildPro | Accounts, roles, configuration, system monitoring and logs | Required administrative role; tenant visibility undecided |
| BuildPro → Email provider | Delivery of authorized event notifications | **Optional** integration; no vendor chosen |
| BuildPro → Push provider | Delivery of authorized device notifications | **Optional** integration; no vendor chosen |
| BuildPro ↔ Storage provider | Authorized attachment storage and retrieval | **Optional** integration; external provider not required by this document |

Messaging and in-app notifications are **core BuildPro capabilities** per Step 2; optional email/push *transport* is not equivalent to removing those capabilities when no external provider is configured. Supporting notes/images appear in the Site Engineer use cases, but the decision to store files locally or through an external storage provider belongs to later design.

## 6. Trust boundaries and authorization rules

### TB-01 — Client → BuildPro backend

- Browser and mobile clients are untrusted. Authenticate the current user and validate incoming data at the backend.
- Check **RBAC + actual organization/project membership + per-record permission + valid state transition**, as applicable, before exposing or changing data.
- Do not trust client-supplied organization, project, supplier, or status identifiers merely because they appear in a request.
- Web and Mobile use one documented backend API contract; the exact session/token design is still a Step 4 technology decision.

### TB-02 — Construction organization and project isolation

- `Project` belongs to one owning organization; users acting on project resources need authorized membership/context.
- A Material Request belongs to one Project. An RFQ belongs to **exactly one Project**.
- A single RFQ may consolidate **multiple approved Material Request items**, but only from that RFQ's own Project. Cross-project sourcing is denied.
- RFQ source provenance is recorded through **`RFQItemSource` only**, not a second `RFQMaterialRequest` association.

### TB-03 — Supplier crossing buyer organization boundary

- A Supplier must belong to the relevant supplier organization and hold an explicit relationship to the requested resource.
- Invited RFQs require authorization through `RFQSupplier`; quotation visibility is supplier-specific. Linked PO/delivery access requires a supplier-owned PO relationship.
- Conversations require explicit participation **and** authorization for their referenced business context.
- Invitation does **not** grant whole-Project access or visibility into another supplier's offer. Denied queries must not disclose competitor information or sensitive resource existence.

### TB-04 — Administrator privilege boundary

- System Administrators can manage platform accounts/roles/configuration and operations according to their authorized capabilities.
- Step 2 describes monitoring as a high-level action but does not specify an approved emergency-access, support impersonation, or tenant business-content read policy.
- Consequently, this architecture **does not automatically grant administrators access to buyer/supplier commercial records**. Such access requires a separate documented security decision, authorization guards, and auditing.

### TB-05 — BuildPro → optional external providers

- Any optional vendor integration is mediated by BuildPro-controlled backend interfaces and credentials.
- Share only necessary payloads and enforce application authorization before retrieving files or sending sensitive data.
- Failure of a notification transport must not roll back an otherwise committed business operation (per Step 4 baseline); detailed retries, queues, and delivery guarantees are deferred to component design.
- Providers have no authority to approve a request, issue an RFQ, award a supplier, or confirm receiving.

## 7. Key business interactions across the system boundary

These scenarios summarize use cases without making this a sequence or container-level diagram.

1. **Project and material demand:** Manager establishes projects/tasks and project members (UC-01–UC-05). Site Engineer on an authorized project creates or edits a *draft* Material Request (UC-12–UC-16); on submission, Manager may approve, reject, or return it for modification (UC-06–UC-09). **Approved** request content is immutable (D01).
2. **RFQ sourcing:** Procurement Officer selects quantities from **one or more approved requests belonging to the same Project** (Step 3 approved sourcing refinement of UC-25), prepares an RFQ, and invites one or more suppliers (UC-25–UC-27). Draft allocations are proposed; issuance validates effective demand quantities transactionally. Supplier access is invitation/resource scoped.
3. **Supplier competition and ordering:** Invited Suppliers submit their own quotations before the allowed deadline (UC-37–UC-39). Procurement reviews, compares, selects supplier(s), and creates one or more supplier-specific POs without a second Manager approval (UC-28–UC-31). Competitors' quotations stay confidential; one RFQ currency applies to quotes and POs (D03).
4. **RFQ cancellation:** A Draft or Issued RFQ may be canceled according to controlled rules, with effective allocations released and historical source associations preserved **only when no PO exists**. Any PO against the RFQ blocks direct cancellation (D02).
5. **Delivery and receiving:** Supplier updates *authorized shipping/delivery* information (UC-41); Site Engineer on the authorized site records actual quantities, confirms a DeliveryItem **at most once**, and reports shortages/damage/rejection as appropriate (UC-18–UC-20; D05). Additional shipments are new Delivery/DeliveryItem records, not a second confirmation of the original item. The system distinguishes ordered, shipped, received, and accepted quantities.
6. **Business communication and alerts:** Authorized participants send/read context-appropriate messages and users view their own notifications (UC-43–UC-45). Suppliers cannot join a project-wide conversation by virtue of having one RFQ invitation.
7. **Platform administration:** System Administrator manages accounts, roles, platform settings, and logs (UC-46–UC-52) without being granted procurement authority by default.

**Cross-cutting invariant (D04):** Application services enforce authorized state transitions; Web/Mobile clients must not directly assign arbitrary state labels. The *principle* is approved; exact enum codes and edges remain an implementation-planning item.

## 8. Architecture and operational expectations

| Concern | Required direction | Where it is elaborated |
|---|---|---|
| Usability / platforms | Web and Mobile are both part of the approved scope, with appropriate role-based features | Step 4.2 containers and later UI/UX design |
| Security | Backend RBAC, project/organization checks, supplier object permissions, confidential offers | `SECURITY_AND_AUTHORIZATION.md` |
| Data integrity | Project-scoped sourcing, effective allocation accounting, approval immutability, currency rules, confirmed receiving integrity | Step 3 rules; Step 4.2 application boundaries |
| Reliable communication | In-app messaging/notifications are core; outside email/push transport is optional | `CONTAINER_AND_COMPONENT_DESIGN.md` / later ADR |
| Observability and audit | Record-sensitive decisions and relevant user/time/resource information; platform operational logging | Security, API, deployment artifacts |
| Deployment | Complete authorized Web + Mobile + API + database operation locally for evaluation | `DEPLOYMENT_VIEW.md` |
| Technology | Modular monolith + layered architecture is **proposed**; framework, RDBMS, tokens, provider and hosting selection still open | `ARCHITECTURE_DECISIONS.md` |

## 9. Architectural traceability checkpoint

| Architectural statement | Authoritative source(s) | Context section |
|---|---|---|
| 14 functional modules, Web + Mobile, five roles | `docs/requirements/SCOPE_BASELINE.md`; `docs/analysis/MODULES.md` | 2–4 |
| Role operations / manager, engineer, procurement, supplier, admin | `docs/ROLE_PERMISSION_MATRIX.md`; `docs/analysis/USE_CASES.md`; `docs/analysis/ACTOR_MODULE_MATRIX.md` | 3, 5, 7 |
| Multi-role user accounts | `docs/ROLE_PERMISSION_MATRIX.md` — Multiple Roles per User; `docs/design/DATABASE_RULES_AND_CONSTRAINTS.md` — ID-02 | 3 |
| Approved MR immutability (D01) | `docs/design/DECISIONS.md` — D01 | 7 |
| RFQ one-project ownership; multi-request sourcing; `RFQItemSource` exclusively | `docs/design/DECISIONS.md` — previous invariants; `docs/design/DOMAIN_MODEL.md` — relationships | 6–7 |
| Effective RFQ allocation and controlled cancellation (D02) | `docs/design/DECISIONS.md` — D02 | 7 |
| One currency per RFQ, no automatic FX (D03) | `docs/design/DECISIONS.md` — D03 | 7 |
| Backend Core State Machines (D04) | `docs/design/DECISIONS.md` — D04 | 6–7 |
| Site Engineer confirms DeliveryItem once (D05) | `docs/analysis/USE_CASES.md` — UC-18; `docs/design/DECISIONS.md` — D05 | 3, 7 |
| Strict supplier/resource isolation (D06) | `docs/design/DECISIONS.md` — D06; `docs/design/DATABASE_RULES_AND_CONSTRAINTS.md` — ID-09/10 | 3, 6 |
| Proposed single-backend architecture; optional integrations; local execution | `docs/architecture/ARCHITECTURE_BASELINE.md` | 2, 4–5, 8 |

## 10. Source reconciliation findings and unresolved decisions

### Reconciled in this context draft

1. **UC-25 versus Step 3 RFQ scope:** `docs/analysis/USE_CASES.md` walks through selecting *one* approved Material Request; the later approved Step 3 model explicitly supports sourcing **multiple approved requests from one Project** via `RFQItemSource`. This document uses the approved later scope. **Action:** update the detailed UC-25 to show multi-request selection, source quantities, and rejection of cross-project sources.
2. **Supplier Project visibility:** `docs/ROLE_PERMISSION_MATRIX.md` says “View Assigned Projects: Limited” and `ACTOR_MODULE_MATRIX.md` says Supplier Project Management “Limited”; D06 prohibits broad buyer Project access. Here “Limited” means **only narrowly permitted information attached to an invited RFQ, PO, delivery, or explicit conversation**; not a buyer Project list or project membership. **Action:** revise the earlier matrix wording to avoid ambiguity.
3. **Site receiving authority:** Step 2 UC-18 and the permissions matrix **explicitly authorize the Site Engineer**, and Step 3 D05 specifies one confirmation. This is **resolved**, not an open role question.
4. **Multiple Roles per User:** Step 2 explicitly permits combined roles (e.g., Manager + Procurement Officer); Step 3 has `UserRole`. Multi-role support is **confirmed**, not an open question.
5. **Notification/status examples:** UC-41 lists illustrative possible delivery statuses; D04 approves state machines without locking their exact enum values. This document does **not** promote sample labels to definitive physical codes.

### Still open / requires explicit review

- **Administrator tenant visibility:** Step 2 `ACTOR_MODULE_MATRIX.md` uses broad view/monitor labels, while the System Administrator description emphasizes platform administration and nonparticipation in purchasing decisions. Clarify whether and under which exceptional permissions any administrator can read tenant business data, including quotations/messages.
- **Detailed state/transition codes:** Exact RFQ, quote, PO, Delivery, and MR enums/edges, and user permissions per transition, are implementation decisions still needing approval; not a C4 context decision.
- **Post-issue change policy:** PO cancellation/amendment, quote revision/withdrawal after selection, and correcting confirmed receiving are not authorized by this document.
- **External delivery providers:** Choose whether email/push and external storage are used at all; in-app messaging/notifications remain in scope regardless.
- **Missing overview file:** The supplied `docs.zip` does not contain `docs/README.md`; verify whether that expected overview exists and is current in the target repository branch before merging.
- **Older Step 2 alignment:** Update Step 2 descriptions to match the approved D01–D06 model without changing the approved user-facing intent or inventing new permissions.

## 11. Review gate and acceptance checklist

- [x] Five roles checked against Step 2; Site Engineer receiving responsibility confirmed.
- [x] Both Web and Mobile and all 14 Step 2 modules preserved at system-scope level.
- [x] Multiple roles per user confirmed, subject to per-resource and organization checks.
- [x] One-Project RFQ, multi-request sourcing, `RFQItemSource` provenance and cancellation guards aligned with Step 3.
- [x] Supplier confidentiality and strict supplier resource authorization aligned with D06.
- [x] C4 Level 1 boundary remains one BuildPro system with external people and only optional external providers.
- [x] No backend framework, database engine, transport, or hosting vendor asserted approved.
- [ ] Reconcile/update the identified stale Step 2 descriptions (`USE_CASES.md`, permission matrices) in an explicit documentation change.
- [ ] Record an explicit platform-administrator tenant-data access policy in Step 4 security design.
- [ ] Review context diagram and traceability with the team/supervisor and obtain approval.

**Disposition:** **PASS WITH CONDITIONS** for Step 4.1 design consistency. This is a source-aligned *draft*, **not a team/supervisor-approved baseline**. Do not claim that the separate Step 3 implementation gaps are resolved by a system-context diagram.

**Next:** Step 4.2 — `docs/architecture/CONTAINER_AND_COMPONENT_DESIGN.md`, followed by API, security/authorization, deployment, and ADR artifacts according to `ARCHITECTURE_BASELINE.md`.
