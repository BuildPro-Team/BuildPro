# BuildPro — Deployment View

## Current local Docker implementation — Issue 26

The requester authorized additional Docker infrastructure on 2026-10-28. See the [executable local deployment runbook](../implementation/DOCKER_LOCAL_DEPLOYMENT.md) and [verification report](../implementation/DOCKER_INFRASTRUCTURE_REPORT.md). Compose packages the existing React, modular-monolith API and PostgreSQL 18; Flutter stays native. Only Nginx HTTPS is published to loopback; Nginx verifies upstream API TLS while preserving Host/Origin, with no forwarded-header trust. API/database remain private; owned named volumes persist PostgreSQL data and antiforgery Data Protection keys. Migrations/provisioning are separate explicit guarded operations.

This concrete runbook supersedes the historical HTTP/address/configuration candidates below **for this Docker path**. It does not accept unrelated proposed ADRs, public hosting, production operations or unimplemented procurement features. Docker itself is not a university mandate. Actual runtime/device/integration evidence is stated separately in the report.


## 1. Purpose and deployment drivers

Define **where BuildPro's runtime parts execute, how they communicate, and how the team starts, tests, releases, backs up and observes the system** while keeping the MVP realistic for two developers.

| Driver | Requirement or implication | Status |
|---|---|---|
| Local evaluation | Complete Web + Mobile + Backend API + relational database workflow must be runnable locally | **[REQUIRED]** Step 4 baseline / university requirement |
| Web and Mobile | Both client channels use the same backend API and authoritative business rules | **[REQUIRED]** approved scope |
| Business consistency | RFQ allocation, quotation/PO, approval and receiving rules survive failures and concurrent access | **[REQUIRED]** D01–D06 |
| Data separation | Buyer organizations, supplier organizations and individual authorized records are isolated | **[REQUIRED]** D06 and authorization design |
| Low operational complexity | One modular-monolith backend and one logical relational database for the MVP | **[PROPOSED]** architecture baseline |
| Independence from optional services | Core messaging/in-app notifications must function without third-party email or push integrations | **[REQUIRED]** Step 2 scope and Step 4 baseline |
| Optional hosting | A hosted environment may demonstrate accessibility, but cannot replace the local demonstration | **[PROPOSED]** baseline |

**Do not reinterpret 'modular monolith' as 'all clients run in the same OS process'.** Web, Mobile, Backend API and database are C4 **runtime containers** even when there is no Docker installation; the backend business modules remain components *inside one backend application*.

## 2. Environments and proposed promotion path

| Environment | Purpose | Minimum topology | Network/data policy | Status |
|---|---|---|---|---|
| **Developer local** | Independent development, fast tests | Web, Mobile, API, database available to developer | Loopback preferred; test data only | **[PROPOSED]** |
| **Integrated local / demo** | End-to-end team and university evaluation | One stable local API + DB; web browser and locally run mobile client / physical phone over authorized LAN | Bounded LAN exposure; seeded non-sensitive data | **[REQUIRED]** capability; precise setup **[OPEN]** |
| **CI test** | Automated checks without a public runtime | Ephemeral application/test database where feasible | Temporary test secrets, no production data | **[PROPOSED]** |
| **Hosted staging** | Remote integration/UAT if resources allow | Web host + single API deployment + managed/self-hosted relational database | HTTPS, private DB, distinct non-production secrets | **[OPTIONAL / PROPOSED]** |
| **Hosted production** | Post-project or later operational use | Equivalent topology with production-grade safeguards | Approval, monitoring, backup/restore and threat review required before public launch | **[OUTSIDE REQUIRED MVP]** |

**Release promotion proposal:** developer tests → integrated local demo → optional hosted staging → optional production. The project must remain demonstrable if cloud access, a third-party provider or internet connectivity is unavailable. A local-network demo itself may still require working LAN connectivity between devices.

## 3. Deployment diagram A — mandatory local evaluation view

```mermaid
flowchart LR
    subgraph USERDEV["User devices (untrusted client side)"]
        BROWSER["Browser running BuildPro Web"]
        PHONE["BuildPro Mobile app\nEmulator or physical device"]
    end

    subgraph LAN["Authorized local development network"]
        subgraph HOST["Developer / demonstration workstation"]
            WEB["Web dev/static server\nLocal process"]
            API["BuildPro Backend API\nOne modular monolith process"]
            DB[("BuildPro relational database\nLocal process or local DB container")]
            LOCALFILES["Local attachment adapter\nOnly if attachment scope/strategy approved"]
            WEB -->|"Serves browser application"| BROWSER
            API -->|"DB connection\nrestricted to backend"| DB
            API -.->|"Access-checked file operations"| LOCALFILES
        end
    end

    BROWSER -->|"HTTP(S) REST /api/v1\nconfiguration-dependent"| API
    PHONE -->|"HTTP(S) REST /api/v1\nreachable host address"| API
```

**Diagram rules:**

1. **[REQUIRED]** The mobile application and web application never connect directly to the database. Both call the same API.
2. **[PROPOSED]** Run the Web server, API and database locally as processes, or later choose a local container configuration. Docker is *not* an MVP prerequisite.
3. **[PROPOSED]** Prefer API and DB access restricted to the local workstation in development; expose **only the API listener** to an authorized LAN *if* a physical mobile device must call it. Do not expose the DB listener to the phone.
4. **[OPEN]** Local attachment storage, encrypted transit choice for demo, the actual host/port values and physical-device setup depend on later decisions; the diagram does not assert those features are already working.
5. **[REQUIRED]** In-app messaging and notification persistence remains part of the API+database application; optional external delivery services are not needed for the base demonstration.

### 3.1 Example runtime address plan — **illustrative only**

| Client/service | Possible development address pattern | Why it matters |
|---|---|---|
| Web entry point on same workstation | `http://localhost:<WEB_PORT>` | Browser entry for local developer |
| API from web browser on same workstation | `http://localhost:<API_PORT>/api/v1` | Browser connects to backend; requires explicitly configured local-origin policy |
| API from physical phone on same Wi-Fi/LAN | `http://<AUTHORIZED_HOST_LAN_IP>:<API_PORT>/api/v1` | `localhost` *on the phone* refers to the phone, not the workstation |
| API from simulator/emulator | Simulator-specific host route or authorized host LAN address | Host-loopback aliases are platform-dependent; verify actual connectivity |
| DB from backend | Internal DB host/socket + selected DB port | Database listener must not be publicly reachable |

`<...>` values above are **placeholders**, not selected environment variables, tested ports, IP addresses, hard-coded production routes or proof that HTTP is acceptable outside an isolated development demo. If a web client is served over HTTPS, it must not call an HTTP API because of mixed-content policy. For genuine users or any public network, use HTTPS and a reviewed authentication scheme.

### 3.2 Local mobile connection checklist

1. [ ] Confirm laptop and phone are on the **same authorized LAN** (or a documented reachable route) and that peer-to-peer traffic is not blocked by Wi-Fi isolation/VPN.
2. [ ] Start API with a listener reachable via the chosen host network interface **only if needed** for physical phone testing; enforce host firewall restrictions and never bind the database externally.
3. [ ] Set Mobile `API_BASE_URL` (name illustrative) to the correct reachable API origin; **do not use `localhost` for a physical phone**.
4. [ ] If necessary, configure an explicitly scoped **development-only** network-security exception, not a permanent production allowance for cleartext traffic.
5. [ ] Confirm browser CORS permits the actual development web origin; CORS is not a permission system, does not replace authentication, and is not a general requirement for native mobile HTTP clients.
6. [ ] Verify signed-in Manager, Site Engineer, Procurement Officer and Supplier operations on the same backend with resource-scoped access, not a separate phone-only API.
7. [ ] Document device OS, network route, app configuration and any local certificate trust setup in a later reproducible runbook.

## 4. Deployment diagram B — optional hosted topology

```mermaid
flowchart TB
    USERS["Authorized web and mobile users"]
    TLS["HTTPS endpoint / reverse proxy / ingress\nTechnology not chosen"]
    WEB["BuildPro Web application\nStatic host or web server"]
    API["BuildPro Backend API\nOne deployable modular monolith"]
    DB[("Private relational database\nOne logical data store")]
    FILES["Private attachment storage adapter\nOnly if approved"]
    EMAIL["Optional email delivery provider"]
    PUSH["Optional push delivery provider"]

    USERS -->|"HTTPS"| TLS
    TLS -->|"Web traffic"| WEB
    TLS -->|"Authenticated /api/v1"| API
    API -->|"Private DB connection"| DB
    API -.->|"Authorized file operations"| FILES
    API -.->|"Outbound integration"| EMAIL
    API -.->|"Outbound integration"| PUSH
```

This is **[OPTIONAL / PROPOSED]**, not an approved cloud account or deployed infrastructure. The ingress could serve Web and reverse-proxy API routes on one origin (reducing browser CORS configuration), or use two distinct HTTPS origins with an explicit allowlist. The choice belongs in an ADR. Keep the database and any sensitive attachment store non-public; enforce authorization in the backend in either layout.

**Do not add:** required Kubernetes, independent per-module services, public database endpoints, persistent queues, WebSockets/SignalR, object-store buckets or message brokers **merely because the diagram permits later adapters**.

## 5. Runtime boundaries, processes and communication

| Runtime part | Runs where | Depends on | Inbound interface | Security boundary |
|---|---|---|---|---|
| Web UI | User browser; app files served by local or hosted web server | API availability for business operations | Browser loads Web assets; sends API requests | Browser is untrusted; frontend access controls are UX hints only |
| Mobile UI | Physical phone/emulator | Reachable HTTPS API, configured client session | Local app launch | ADR-007 opaque bearer/OS-backed secure storage accepted; device integration pending |
| Backend API | One application process/deployment | DB; optional integrations isolated by adapters | Versioned REST routes (`/api/v1` proposal) | Sole backend policy and business transaction boundary |
| Relational DB | Workstation or private hosted DB service | Persistent data volume + migrations | Server-only DB connection | Schema constraints + restricted credentials |
| In-app messages / notifications | **Within backend modules** and logical DB model | DB | Through authorized API endpoints | No third-party delivery dependency |
| File handling | Local/private backend adapter, if enabled | Storage policy and authorization | Indirectly through backend-controlled API | No public sensitive attachment URLs |
| Optional email/push transport | External provider, if approved | Secrets, outbound connectivity, delivery policy | Backend-to-provider only | No provider allowed to bypass tenant/resource checks |

For all deployments, the logical backend modules and their 30 entities remain consistent with Step 3; a separate database per business module is **not** part of this design.

## 6. Configuration and secrets contract — proposed categories

**[PROPOSED]** Keep configuration environment-specific and credentials out of version control. The following names are **illustrative interface candidates**, not an approved `.env` schema or working application configuration.

| Key candidate | Meaning | Developer local | Integrated demo | Optional hosted |
|---|---|---|---|---|
| `APP_ENV` | Development/demo/hosted operating mode | `development` | `demo` | `staging` / `production` |
| `API_LISTEN_HOST` | API bind interface | Loopback first | Approved LAN interface if required | Internal listener behind ingress |
| `API_PORT` | API port | Select/document | Select/document | Internal service port |
| `WEB_ORIGIN` | Permitted browser origin(s) | Exact local dev origin | Exact demo origin | Exact HTTPS origin(s) |
| `API_BASE_URL` | API address configured per client build/runtime | Loopback where valid | Device-reachable host | HTTPS public API origin |
| `DB_CONNECTION` | DB connection information (secret) | Local test DB | Demo DB | Private hosted DB |
| `AUTH_SIGNING_KEY` or equivalent | Secret/key material *only if the selected auth design uses one* | Protected development key | Distinct demo key | Managed secret/key lifecycle |
| `FILES_STORAGE_MODE` | Local/private file adapter if attachments approved | None or local | Based on reviewed scope | Private provider if chosen |
| `LOG_LEVEL` | Minimum diagnostic verbosity | Debug without secrets | Info | Info/warning by policy |
| `EMAIL_PROVIDER_CONFIG` / `PUSH_PROVIDER_CONFIG` | Optional external notification transport | Absent/disabled | Optional | Optional if approved |

**Configuration protections:**

- Never commit actual `.env`, signing keys, database credentials, certificates/private keys, provider API tokens or real customer data.
- Commit **only an example configuration** (e.g., `.env.example`) with placeholders and clear comments after the stack is selected.
- Give API runtime **least-privilege DB credentials**; schema migrations may require a distinct higher-privilege deployment identity.
- Use distinct demo/staging/production credentials; do not reuse signing keys, data, or production credentials in local development.
- Configure trusted web origins explicitly; `*` is not a substitute for authorization. Cookie-based cross-site auth, if selected, needs separate CSRF and SameSite design.
- Store access tokens and refresh credentials according to the final Security ADR; avoid including them in logs, URL query strings or exported crash reports.
- Fail startup clearly if required config is missing or insecure for the selected environment; **do not silently fall back to production** settings.

## 7. Data storage, migrations, seeding and rollback boundaries

### 7.1 Database lifecycle

1. **[REQUIRED]** Preserve relational integrity (PKs, FKs, NOT NULL, unique constraints and controlled multi-row transactions) for the **30-entity** approved domain model. The selected engine and concrete SQL migrations remain **[OPEN]**.
2. **[PROPOSED]** Generate and version migration files alongside backend source after schema/tool selection. Record migration order and applied version; execute migrations deliberately before launching an updated API.
3. **[REQUIRED]** Ensure Step 3 approved `RFQ.currency_code`, sourcing via `RFQItemSource` **without** `RFQMaterialRequest`, and the confirmed-receipt invariants are reflected in the final implementation schema.
4. **[PROPOSED]** Validate schema equivalence with ERD/Data Dictionary at every migration review; run clean-database install and upgrade-from-previous-version tests where relevant.
5. **[OPEN]** Schema-specific indexes, isolation strategy, money precision/rounding, concurrency controls, migration CLI and transaction semantics depend on the technology ADR and Step 3 validation.

### 7.2 Seed data policy

**[PROPOSED]** Provide **non-sensitive, deterministic demo fixtures**, clearly separated from migrations and production credentials, covering:

- Two unrelated construction organizations and two Projects (at least one in each buyer organization).
- Two Supplier organizations and two Supplier accounts; no implied access across organizations.
- Manager, Site Engineer, Procurement Officer, System Administrator and one **multi-role** buyer user.
- Material catalog entries, request/approval history, an RFQ sourcing more than one approved request within one Project, two invited suppliers and private quotations.
- A supplier-specific Purchase Order, partial Deliveries and a DeliveryItem eligible for single confirmation; authorized conversations and private notifications.
- Negative fixtures for cross-tenant Project lookup, competitor quotation lookup, duplicate receiving and canceled/awarded RFQ guards.

Seed identities/password setup requires the selected authentication implementation. Never provide universal/default demo credentials in the repository or use production user data as fixtures. Demo seeding must be explicit and **disabled by default outside designated test/demo environments**.

### 7.3 Backups, restore and recovery

**[PROPOSED]** For the local demo, document a repeatable **database export/backup and restore procedure** chosen for the actual DB engine, and keep any approved local attachments consistent with the backup snapshot. Rehearse the **restore**, not just backup creation. Do not imply that a schema rollback is always safe or that a DB backup alone includes attachments.

**[OPEN]** Backup frequency, retention duration, encryption, storage location, recovery time/data loss targets (RTO/RPO), administrator access and real production operational requirements have not been approved. Hosted production requires a separate recovery decision before real business use.

### 7.4 Deployment rollback strategy

**[PROPOSED]** Use versioned release artifacts and backward-compatible schema changes where practical: apply compatible migrations → deploy API → verify → switch Web/Mobile clients. Because Mobile releases may be installed on older clients, avoid abruptly deleting fields/routes. If a migration is destructive or data-transforming, require a migration-specific recovery plan and verified backup before release. Application-binary rollback **does not guarantee** database rollback.

## 8. Start, stop and local-demo runbook contract

**These steps define the runbook that should be implemented after selecting the technology stack; they are not executable commands.**

### 8.1 Startup sequence — candidate

1. Obtain the correct approved code branch/release and toolchain versions from a future `README` or setup guide; restore package dependencies.
2. Load a **non-committed** local/demo configuration containing only valid development credentials.
3. Start the selected relational DB (local process or approved container) and confirm application credentials can reach it.
4. Apply pending reviewed schema migrations; do not drop/re-create a non-empty database automatically.
5. Seed demo fixtures only in the explicitly designated **demo/test** database (idempotently, once per known dataset version).
6. Start **one backend API** and check an operational health endpoint once it is implemented.
7. Start/build the Web client against that backend; verify the actual served origin matches API CORS policy when cross-origin.
8. Build/launch the Mobile client; for physical phones, configure a reachable host IP/domain and approved LAN or certificate setup.
9. Verify sign-in and a minimal authorized read from **both** clients before beginning the live demonstration.

### 8.2 Shutdown/reset — candidate

- Stop clients/API gracefully; allow in-flight DB transactions to commit or fail atomically.
- Preserve normal test data between starts unless an operator explicitly requests an **isolated demo reset**.
- Provide a separate, guarded reset script only for disposable demo databases; never use a destructive reset command against real tenant data.
- Verify that log/archive/backup locations are understood before deleting local volumes or temporary files.

### 8.3 Operational health signals (proposal)

| Signal | Purpose | Minimum expected behavior | Decision dependency |
|---|---|---|---|
| API liveness | Is API process responding? | Does **not** require an active authenticated user | Route/access policy, framework |
| API readiness | Can API serve traffic requiring DB? | Reports unhealthy when required DB/migration state unavailable; safe error only | DB/health implementation |
| DB connectivity/migration version | Catch mismatched DB or stale schema | Logged to operator channel, **not** in public response | Selected migration stack |
| Web availability | Web asset server responds | Browser loads client correctly | Web build/hosting choice |
| Mobile reachability | Phone/emulator can reach API | Authenticated sample API call completes | Device networking/config |
| Optional provider status | Diagnose email/push outages | Provider outage does not falsely mark committed RFQ/PO transactions unsuccessful | Delivery policy |

A future readiness endpoint must not expose connection strings, stack traces, schema internals or user/business data.

## 9. Network, transport and access-control deployment policy

**[REQUIRED]** All hosted/shared-environment client-to-API traffic uses HTTPS; any **[PROPOSED]** local cleartext exception must be confined to an explicitly documented test network, test accounts/data and approved device setup. Prefer HTTPS where feasible even for local phone testing.

- **Client-to-API:** authenticate every protected request and apply backend role **plus** current organization/project/resource checks. Network placement does **not** grant access.
- **API-to-DB:** keep credentials server-side and DB on loopback/private network. Never allow browser/mobile direct database access; constrain ingress/firewall rules.
- **Browser origins:** explicitly allow intended web origins if separate; do not use wildcard CORS as an access-control mechanism. Native client connectivity is not granted by CORS configuration.
- **Ingress/proxy:** if adopted, forward verified scheme/host headers safely; do not blindly trust arbitrary `X-Forwarded-*` values. Define body size/timeout/upload policy after attachment requirements are approved.
- **Authentication:** [ADR-007 session contract](AUTHENTICATION_SESSION_CONTRACT.md) accepts PostgreSQL opaque sessions, Web Secure/HttpOnly cookie with CSRF, Mobile secure-storage bearer, expiry and committed revocation. Backend implementation has [local verification evidence](../implementation/AUTHENTICATION_VERIFICATION.md); client UI/storage and deployment remain separate work. Use trusted HTTPS and same-origin Web/API; existing local HTTP connectivity examples are for public foundation/health, not credential-bearing use. Proxy/origin/certificate/Data Protection key provisioning remains operational work; do not disable TLS verification for device demos.
- **File access:** protect delivery-discrepancy images and any attachments with authorization checks; file-storage selection and signed/private URL policy are **[OPEN]**.
- **Supplier segregation (D06):** invited suppliers can access only explicitly authorized RFQs; own quotes/POs/deliveries and contextual conversations. Invitation never allows project-wide browsing, and DB/internal networks do not bypass this rule.
- **System Administrator:** account/platform operations **do not imply access to confidential tenant quotations or messages**. Any elevated support access needs a separately approved security policy.
- **Logging:** redact credentials, tokens, private message text and supplier-private commercial payloads. Error responses avoid stack traces and confidential IDs/details.

## 10. Reliability and critical business workflows during deployment

| Workflow/failure case | Required observed behavior | Deployment/implementation implication |
|---|---|---|
| Manager approves MR (D01) | Approved MR content becomes immutable | State transition + data transaction in backend/DB |
| Two buyers race to issue RFQ for same available sources (D02) | No over-allocation; at most available approved demand effectively claimed | DB transaction/concurrency strategy tested |
| RFQ cancellation with no PO (D02) | Effective allocations released, history retained | Atomic transaction; no delete-and-reseed workaround |
| RFQ cancellation with existing PO (D02) | Reject | Existing PO check in transaction |
| RFQ currency and quote/PO price (D03) | One ISO 4217 currency; no auto-conversion | Final SQL and validation consistent |
| Status mutation (D04) | Only named authorized commands perform valid transitions | No generic open status PATCH |
| Two phones/clients confirm same DeliveryItem (D05) | At most one confirmed receipt; second action rejected without overwriting snapshot | Database atomic guard, independent of app UI |
| Supplier attempts competitor record access (D06) | Denied without existence/data leakage | Resource-scoped query and DTO projections |
| API drops connection during command | Client must reconcile actual committed state before retrying unsafe write | Idempotency/command-result strategy **[OPEN]** |
| Optional email/push provider unavailable | Business commit remains valid; core in-app behavior remains testable | Post-commit delivery proposal; exact retry/outbox design **[OPEN]** |
| Database unavailable | Protected business operations fail safely; no fabricated success | Readiness and sanitized error handling |

A demo should **not** simulate success while the authoritative backend or database is unavailable, and must not allow local testing shortcuts to disable RBAC/resource checks.

## 11. CI/CD and reproducibility strategy — proposal

**No CI/CD tool, GitHub Actions workflow, Docker configuration or release mechanism has been implemented or approved by this document.** GitHub is required for team collaboration, but exact pipeline tooling remains a separate decision.

### 11.1 Candidate pipeline

```mermaid
flowchart LR
    PR["Pull request / reviewed change"] --> STATIC["Format, lint, secret/dependency checks"]
    STATIC --> BUILD["Build API + Web + Mobile where feasible"]
    BUILD --> TEST["Unit + API/authorization + DB integration tests"]
    TEST --> SCHEMA["Migration + clean-install test"]
    SCHEMA --> ART["Versioned artifacts + release notes"]
    ART -.-> DEMO["Local integrated demo / manual acceptance"]
    ART -.-> HOST["Optional staging deployment"]
```

Minimum proposed quality gates:

1. Source builds from a clean clone with pinned/declared tool versions.
2. Migrations can initialize an empty demo DB without manual editing; no unreviewed destructive DDL.
3. All API/role/resource isolation tests pass in automated test database, including D01–D06 negatives.
4. Web/Mobile API compatibility validated against one reviewed OpenAPI contract once published.
5. A local integrated startup and actual mobile-client connection are documented and manually verified.
6. Secrets are supplied at runtime; CI does not print them or reuse real tenant data.
7. Only reviewed changes are merged to `main` according to team policy; no assumption that branch protection or deployment workflows already exist.

**Build-once/deploy-many** is a good target for API/Web artifacts when feasible; mobile binaries may use platform-specific build/signing and distribution steps. Specific build tools and signing practices are **[OPEN]** until Flutter/other mobile framework is selected.

### 11.2 Optional Docker Compose approach — **not committed**

If the team selects Docker after verifying a simpler process-based local run, a **proposed** Compose stack would have the following logical services:

- `api` — one backend container for all business modules.
- `db` — one private relational database with a named persistent volume.
- `web` — local web asset/dev server **if** packaging it is helpful; an ordinary dev server outside Compose is also acceptable.
- `migration` — one-shot migration execution, if the chosen framework requires a separate lifecycle.

Avoid a required `mobile` Docker service: an actual phone/emulator runs the Mobile client, not a backend server container. Do not place DB credentials in committed Compose YAML; use environment injection/secret management. If attachment storage is chosen, determine volumes/permissions/backups in a separate decision. A concrete `compose.yaml` must be written **after** database/backend/framework/ports are selected, not guessed here.

## 12. Failure modes, support and observability

| Symptom | First check | Never bypass |
|---|---|---|
| Web loads, API calls fail | API host/port and reachable route; origin/CORS, TLS and auth | Server authorization |
| Phone works in emulator but not physical device | `localhost` misuse, Wi-Fi isolation, host listener, firewall, device cleartext/TLS policy | TLS requirements beyond isolated dev |
| API starts, endpoints return DB error | DB service status, credentials, migration version | Schema constraints/migration review |
| Unauthorized supplier sees/attempts other RFQ | Resource query filters, `RFQSupplier` invitations, related PO ownership | D06 object-level checks |
| Concurrent RFQ/receipt actions produce duplicates | Transaction guards, uniqueness/isolation, consistent retry handling | D02/D05 invariants |
| Emails/push fail | Optional provider config/connectivity and pending event policy | Core business transaction/in-app requirements |
| Demo state inconsistent after reset | Wrong environment or seed version | Safe reset guard and persistent data protection |

**[PROPOSED]** Operator logs should include UTC timestamp, operation name, sanitized error code, correlation/request ID and environment/release version. Do not log passwords, raw tokens, message bodies, private quotations or unnecessary personal data. **[OPEN]** A durable cross-system audit/event table is not in the approved Step 3 30-entity model; explicitly decide whether a separate audit store/entity is required before creating one. Operational logs are not a substitute for approved business decision history.

## 13. Acceptance / demonstration verification matrix

*All rows describe tests **to be performed**. Nothing below is a passed execution result.*

| ID | Test / evidence to collect | Expected result | Basis |
|---|---|---|---|
| DEP-01 | Clean checkout and documented local startup | Web, one API and DB operate without cloud dependencies | Step 4 baseline |
| DEP-02 | Mobile emulator or locally installed mobile app calls local API | Same API contract as Web; authorized login/read works | Step 2 platforms |
| DEP-03 | Physical phone on authorized LAN, if selected for demonstration | Real network route succeeds; no DB exposure | Step 4 baseline |
| DEP-04 | Two buyer tenants access separate Projects | No cross-organization leakage | Step 3 / security |
| DEP-05 | Supplier A invited to RFQ; Supplier B not invited | Only correctly authorized supplier records visible | D06 |
| DEP-06 | Supplier attempts competitor quotation or buyer Project | Denied without data disclosure | D06 |
| DEP-07 | Approve MR then attempt editing approved items | Edit rejected | D01 |
| DEP-08 | Issue RFQ sourcing multiple approved MRs in same Project | Allocations reconcile under one RFQ | Approved Step 3 |
| DEP-09 | Issue RFQ sourcing from another Project | Atomic rejection | Step 3 provenance |
| DEP-10 | Cancel unawarded RFQ; try cancellation after any linked PO | First governed release; latter rejected | D02 |
| DEP-11 | Submit quote/PO with different currency | Rejected; no automatic FX | D03 |
| DEP-12 | Concurrent RFQ issue against scarce approved quantities | No oversourcing or partial invalid commit | D02 |
| DEP-13 | Confirm DeliveryItem on Web/Mobile twice | Only one immutable confirmed snapshot | D05 |
| DEP-14 | Disable optional external email/push services | Core workflows and in-app messages/notifications remain usable | Step 2 / Step 4 baseline |
| DEP-15 | Stop DB while API is running | API reports unavailable safely; no success forged | Resilience proposal |
| DEP-16 | Apply migration to clean DB and rerun documented setup | Reproducible schema; no unintended destructive reset | Migration proposal |
| DEP-17 | Create and restore a demo backup in isolated environment | Restored application state consistent, attachments included if enabled | Recovery proposal |
| DEP-18 | Attempt unauthorized file, log, health or diagnostics access | No credentials, internals or sensitive content leaked | Security design |
| DEP-19 | Mobile/Web on differing client versions if compatibility is claimed | Published API compatibility policy demonstrably met | API contract proposal |
| DEP-20 | CI pipeline on PR, if configured | Traceable build/test artifacts and actionable failures | CI/CD proposal |

**Evidence record template (fill only after execution):** `Date | Git commit | Environment | DB migration version | Test ID | Result (PASS/FAIL/BLOCKED) | Evidence link | Tester`.

## 14. Open decisions — close in Step 4.6 / implementation planning

| ID | Decision requiring approval | Risk if postponed | Target |
|---|---|---|---|
| DEP-O01 | Backend, Web and Mobile frameworks and RDBMS engine | No reproducible actual commands/builds/migrations | Architecture ADR |
| DEP-O02 | Local startup packaging: native processes vs Docker Compose | Onboarding/demo inconsistency | Architecture ADR |
| DEP-O03 | Dev/demo binding ports, host address, LAN routing, HTTPS/dev certificate policy | Mobile device can't connect or insecure exposure | Deployment runbook + security ADR |
| DEP-O04 | API hosting origin, proxy, CORS and URL versioning | Web/mobile auth/connectivity breaks | API + deployment ADR |
| DEP-O05 — PARTIAL | ADR-007 session format/storage/expiry/revocation accepted; no JWT signing/refresh. HTTPS/device trust and antiforgery Data Protection key operations pending | Verify concrete hosting/proxy/key/device arrangement before authenticated demo | ADR-007 session contract |
| DEP-O06 | Final migrations tool, versioning, data reset/seed policy, SQL concurrency/precision | D01–D05 rules not guaranteed | DB implementation ADR |
| DEP-O07 | Attachment storage and serving, URLs, access control, sizes/backups | Delivery evidence leaks or disappears | Storage/security ADR |
| DEP-O08 | Logging, audit storage, retention, backup/restore scope, RTO/RPO | Weak incident response and unverifiable recovery | Operations ADR |
| DEP-O09 | Notification transport mechanism: optional push/email and retry behavior | Misleading success/reliability promises | Messaging ADR |
| DEP-O10 | CI tool, release versioning, test coverage threshold, secret scanning | Undetected regression during team merge | CI/CD ADR |
| DEP-O11 | Hosted deployment need, provider, budget and environment data policy | Unnecessary scope, privacy and cost exposure | Team/supervisor decision |
| DEP-O12 | Exact status/transition tables and API client retry/idempotency behavior | Incorrect production/demo behavior under duplicates | Step 3 D04 refinement + API ADR |
| DEP-O13 | Platform administrator tenant-business-data access exceptions | Privilege escalation and unclear incident support | Security SEC-01 |
| DEP-O14 | Offline Mobile use and sync behavior | False expectation of offline writes/receiving | Explicit scope/UX decision; **not in required MVP by default** |

**No open decision should be silently treated as approved.** Select technologies in Step 4.6, then revise this deployment document with actual reproducible setup commands, version constraints and tested network details.

## 15. Architectural traceability checkpoint

| Deployment obligation | Trace source | Consequence |
|---|---|---|
| Both Web and Mobile, five roles, 14 functions | Step 2 `SCOPE_BASELINE.md`, `MODULES.md` | Both clients use one backend; include meaningful role workflows |
| One Project per RFQ, source reconciliation, 30 logical entities | Step 3 domain/ERD/rules | One relational DB and transactional source allocations |
| MR immutability, cancellation, currency, state machines, receiving, supplier isolation | Step 3 `DECISIONS.md` D01–D06 | Same backend guard regardless of deployment/client |
| Modular monolith, layers, optional providers, local deployment | Step 4 `ARCHITECTURE_BASELINE.md` | One deployable backend, local end-to-end functionality |
| C4 container boundaries and component interfaces | Step 4 `CONTAINER_AND_COMPONENT_DESIGN.md` | Web/Mobile/API/DB topology; no independent module services |
| REST contract & response conventions | Step 4 `API_CONTRACT_PLAN.md` | Shared `/api/v1` candidate API; contracts unchanged by hosting |
| RBAC + object-level policies and admin access boundary | Step 4 `SECURITY_AND_AUTHORIZATION.md` | Network placement and role alone never grants tenant record access |

## 16. Step 4.5 engineering review gate

### Architecture/documentation checks

- [x] Local end-to-end topology identified for Web, Mobile, one Backend API and relational DB.
- [x] C4 container semantics kept separate from Docker processes/services.
- [x] Optional hosted deployment does not substitute for mandatory local execution.
- [x] Physical phone reachability, `localhost` behavior, CORS and backend-only DB access addressed.
- [x] Core in-app messages/notifications preserved without external push/email dependencies.
- [x] D01–D06 linked to runtime, transactional and acceptance behavior.
- [x] Secrets, configurations, migrations, backups, seeding, health, CI/CD and failure handling described without asserting implementation.
- [x] Unrelated technology/attachment/hosting choices remain explicitly open; ADR-007 session choice separately accepted, operational verification pending.

### Required verification before sign-off

- [ ] Team reviews diagrams and confirms one repeatable local topology.
- [ ] Step 4.6 approves the technologies needed for actual setup commands.
- [ ] Security/API ADRs close network, token, data storage and resource-isolation operational details.
- [ ] README/runbook and optional Compose configuration created and tested **after** technology selection.
- [ ] A clean local setup works and **both** Web and Mobile connect to the same API.
- [ ] D01–D06 automated/negative tests and end-to-end demo are executed with recorded results.
- [ ] Backup/restore and, if deployed, public HTTPS/DB privacy are validated.
- [ ] Review outstanding Step 2 vs Step 3 documentation wording in a separate controlled change.
- [ ] Team/supervisor acceptance and reviewable PR before merging architecture to `main`.

**Current disposition:** **DRAFT / READY FOR ENGINEERING REVIEW**, **not** approved or implemented.  
**Next planned artifact:** `docs/architecture/ARCHITECTURE_DECISIONS.md` — Step 4.6, explicit ADRs and technology choices.
