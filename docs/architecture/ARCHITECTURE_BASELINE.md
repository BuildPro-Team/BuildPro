# BuildPro — Architecture Baseline

**Authentication update 2026-10-24:** ADR-007 is ACCEPTED for opaque PostgreSQL sessions, Web HttpOnly cookie / Mobile bearer transport. See the [session contract](AUTHENTICATION_SESSION_CONTRACT.md). Backend authentication is implemented with [executed evidence](../implementation/AUTHENTICATION_VERIFICATION.md); client screens/storage remain separately scoped; other architecture proposals retain their status.

## 1. Objective

Define a practical architecture for BuildPro that supports both a **Web Application** and a **Mobile Application**, keeps all critical business rules in the Backend, and supports a B2B construction-procurement workflow without unnecessary operational complexity.

Both client applications should expose the appropriate core operations for their target users; the web application must not be reduced to a small administrator-only dashboard.

## 2. Proposed architecture style

**Modular Monolith with Layered Architecture** is the proposed baseline for the MVP.

- **One deployable backend application**, divided into clearly isolated business modules.
- **Two client applications:** Web and Mobile, sharing a documented REST API.
- **One relational database**, with migrations and explicit foreign-key constraints.
- Optional integrations (email, push notifications, file/object storage) connect through backend-defined interfaces; they do not bypass authorization.

### Why this fits the graduation project

- The project has a two-person team and a limited delivery window.
- RFQ, approval, quotation, PO, and receiving rules frequently participate in the same transactions.
- A modular monolith simplifies local startup, debugging, data consistency, CI/CD, and demonstration.
- Modules can be extracted into separate services later if proven necessary; **microservices are not required for the MVP**.

The proposed style is not a claim that a specific programming framework or database engine has already been approved.

## 3. High-level architecture

```mermaid
flowchart TB
    WEB[Web Application] -->|HTTPS / REST + session cookie| API[BuildPro Backend API]
    MOBILE[Mobile Application] -->|HTTPS / REST + opaque bearer| API
    API --> AUTH[Authentication & Authorization]
    API --> BUSINESS[Business Modules]
    BUSINESS --> DATA[Data Access / Persistence]
    DATA --> DB[(Relational Database)]
    BUSINESS --> EVENTS[Notifications / Messaging Coordination]
    EVENTS --> EXT[Optional Email / Push Delivery]
    BUSINESS --> FILES[Optional File Storage Adapter]
```

**Trust boundary:** Client requests are untrusted. The API authenticates the user, validates permissions and resource ownership, applies business rules, and only then performs database changes.

## 4. Backend layering

| Layer | Responsibility | Examples |
|---|---|---|
| API / Presentation | HTTP endpoints, request validation, response formats, auth entry points | `POST /api/rfqs`, `GET /api/projects/{id}` |
| Application | Use-case orchestration and transactional coordination | Approve request, issue RFQ, submit quotation, create PO |
| Domain | Core business entities and invariants | RFQ belongs to one Project; approved request cannot be edited |
| Infrastructure | Database, migrations, files, notification transport, logging | Repository implementation, email adapter |

Dependencies should point inward to the application/domain rules. Controllers and client apps must not directly manipulate database tables.

## 5. Proposed business-module boundaries

| Module | Main responsibilities |
|---|---|
| Identity & Organization | Users, organizations, roles, access policies |
| Project & Task | Project membership, tasks, task material requirements |
| Material & Supplier Catalog | Standard materials, categories, supplier listings |
| Material Request & Approval | Request items, manager decisions, approved immutability |
| RFQ & Sourcing | RFQ items, source allocations, supplier invitations |
| Quotations & Awards | Supplier offers, comparison, item-level selection |
| Purchase Orders | Supplier-specific orders and ordered item quantities |
| Delivery & Receiving | Partial shipments, single confirmed receiving per delivery item, discrepancies |
| Messaging & Notifications | Contextual messages and user-directed system notifications |
| Dashboards & Reporting | Role-specific views of existing business data |

**Module boundaries are logical, not separate deployable services.** Each module has its own application services and persistence interfaces; cross-module calls go through explicitly defined contracts.

## 6. Confirmed business invariants carried from Step 3

1. **Each RFQ belongs to exactly one Project.**
2. One RFQ may consolidate approved Material Request items from that same Project only.
3. **`RFQItemSource` is the only stored RFQ-to-request source association**; there is no `RFQMaterialRequest` table.
4. RFQs can be sent to one or multiple invited suppliers, with offers isolated from competitors.
5. A Supplier can access only explicitly authorized RFQs, quotations, POs, deliveries, or conversation contexts (**strict resource-based access**).
6. Approved Material Requests are immutable. New needs require new approved requests.
7. **Controlled RFQ cancellation:** release source allocations when cancellation is allowed before POs exist; do not directly cancel RFQs with existing POs.
8. A single RFQ establishes one currency for its commercial flow; there is **no automatic currency conversion** in the MVP.
9. Core state machines govern legal status transitions; client applications cannot arbitrarily set entity states.
10. Receiving supports **one confirmed receiving action per Delivery Item**, with separately tracked shipped/received/accepted quantities and discrepancies.
11. One RFQ may produce multiple Purchase Orders, but each PO belongs to one supplier and traces to the RFQ's Project.

## 7. Authorization and data isolation

- **Authentication:** accepted ADR-007 centralized identity with PostgreSQL opaque sessions; Web HttpOnly cookie/CSRF, Mobile secure-storage bearer. Current-state validation and resource authorization remain server-side; implementation pending.
- **RBAC:** broad capability checks based on assigned roles (Manager, Site Engineer, Procurement Officer, Supplier, System Administrator).
- **Resource-based authorization:** every sensitive request checks the specific Project, Material Request, RFQ invitation, Quotation, PO, Delivery, or Conversation the user is trying to access.
- **Organization isolation:** a construction company's data is scoped to its organization; supplier access across organization boundaries is granted only for specific invited/awarded business records.
- **Server-side enforcement:** UI filtering is not a security boundary; every protected API operation repeats the check.
- **Auditability:** actor, action, time, and relevant record identifiers should be retained for business-sensitive transitions.

## 8. Example use-case flow — Create and issue RFQ

```mermaid
sequenceDiagram
    participant P as Procurement Client (Web/Mobile)
    participant API as Backend API
    participant RFQ as RFQ Application Service
    participant Auth as Authorization Service
    participant DB as Relational Database
    P->>API: Request RFQ creation (Project + source items + suppliers)
    API->>Auth: Verify procurement permission and project access
    Auth-->>API: Authorized / denied
    API->>RFQ: Create draft and source allocations
    RFQ->>DB: Transaction: verify approved sources, project match, quantities
    DB-->>RFQ: Draft RFQ saved
    RFQ-->>API: Draft response
    API-->>P: RFQ draft identifier
    P->>API: Issue RFQ
    API->>RFQ: Validate transitions, source reconciliation, invited suppliers
    RFQ->>DB: Transaction: mark issued and record invitations
    DB-->>RFQ: Committed
    RFQ-->>API: Issued
    API-->>P: Issued status
```

On a failed validation, no partial sourcing allocation or issued state should remain committed. Supplier notifications are initiated after successful business-state persistence and should not cause the entire RFQ issue operation to fail if an external notification provider is unavailable.

## 9. API contracts and client consistency

- REST resources cover all major project, procurement, supplier, delivery, and messaging workflows.
- Use one API contract (eventually OpenAPI/Swagger) for both clients.
- Validate identity and input at the API boundary and enforce domain rules in backend services.
- Use predictable pagination, filtering, status codes, and standardized error responses.
- API responses must not leak quotations from competing suppliers.
- Web and Mobile can have different layouts while exposing the same eligible business capabilities per user role.

## 10. Deployment and operations baseline

The complete system **must run locally** for evaluation:

```text
Web client --------\
                    >---- Local Backend API ---- Relational Database
Mobile client -----/
```

For testing on a physical phone, the backend must be reachable from that phone over an authorized local network and configured with the correct API base URL. A hosted environment and container-based setup are desirable enhancements after a repeatable local startup path is confirmed.

Log operational events and failures, use migrations for schema changes, and avoid placing credentials in committed source files.

## 11. Technology decisions — intentionally open

The following choices must be made during Step 4, and should not be presented as already approved:

| Decision | Options to evaluate | Evaluation criteria |
|---|---|---|
| Backend framework | ASP.NET Core, Node.js framework | Team proficiency, API development, authorization, maintainability |
| Web framework | React or another suitable web UI framework | Team experience, component reuse, dashboards |
| Mobile framework | Flutter or suitable alternative | Supported devices, API integration, team familiarity |
| Relational database | PostgreSQL, SQL Server, or compatible RDBMS | Constraints, migrations, tools, local setup |
| Authentication | ADR-007 accepted opaque PostgreSQL sessions | Cookie/CSRF for Web, secure-storage bearer for Mobile, committed revocation and current resource authorization obligations; backend sessions implemented, client UI/storage separate |
| Messages and notifications | Polling, WebSocket/SignalR, push provider | MVP effort, real-time needs, deployment costs |
| Deployment tooling | Local scripts, Docker Compose, optional cloud | Reproducibility, university requirements |

Select technologies together only after confirming local development environments and expected responsibilities for both team members.

## 12. Next architecture artifacts

1. `docs/architecture/SYSTEM_CONTEXT.md` — external actors, clients, providers, and trust boundaries.
2. `docs/architecture/CONTAINER_AND_COMPONENT_DESIGN.md` — deployable units, module interfaces, dependencies.
3. `docs/architecture/API_CONTRACT_PLAN.md` — resource groups, auth contract, error conventions.
4. `docs/architecture/SECURITY_AND_AUTHORIZATION.md` — RBAC + resource permission matrix and examples.
5. `docs/architecture/DEPLOYMENT_VIEW.md` — local and optional hosted deployment.
6. `docs/architecture/ARCHITECTURE_DECISIONS.md` — recorded ADRs and selected technologies.

**Review gate:** Do not merge the architecture branch until chosen technical decisions and diagrams match the approved Step 2 and Step 3 business rules.
