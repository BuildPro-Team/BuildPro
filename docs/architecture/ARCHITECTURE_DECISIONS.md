# BuildPro — Architecture Decisions (ADR Register)

### 0.1 Reviewed project sources

- **Step 2:** `docs/requirements/SCOPE_BASELINE.md`, `docs/analysis/MODULES.md`, `docs/analysis/USE_CASES.md`, `docs/analysis/ACTOR_MODULE_MATRIX.md`, `docs/ROLE_PERMISSION_MATRIX.md`.
- **Step 3:** `docs/design/DOMAIN_MODEL.md`, `docs/design/ENTITY_RELATIONSHIPS.md`, `docs/design/ERD.puml`, `docs/design/DATA_DICTIONARY.md`, `docs/design/DATABASE_RULES_AND_CONSTRAINTS.md`, `docs/design/DECISIONS.md`; `docs/DECISIONS.md` includes the Step 3.7 review and outstanding synchronization work.
- **Step 4:** `ARCHITECTURE_BASELINE.md`, `SYSTEM_CONTEXT.md`, `CONTAINER_AND_COMPONENT_DESIGN.md`, `API_CONTRACT_PLAN.md`, `SECURITY_AND_AUTHORIZATION.md`, `DEPLOYMENT_VIEW.md`.

### 0.2 Precedence and statuses

1. **[APPROVED BUSINESS RULE]**: Scope and explicitly approved Step 3 D01–D06; technical ADRs cannot weaken these rules.
2. **[RECOMMENDED / PROPOSED]**: Our preferred design, awaiting review; may be replaced without pretending a previous decision was approved.
3. **[OPEN]**: Missing team/business/security choice; not safe to code or expose affected feature until resolved.
4. **[ACCEPTED]**: Record explicit approval, date, rationale, owner and evidence separately from implementation/test evidence. **ADR-007 is ACCEPTED by explicit project-requester approval on 2026-10-24; backend implementation/test evidence is linked under ADR-007; review/CI remain separate gates.** Other ADR statuses are unchanged; other-developer/CI review and supervisor sign-off are not implied.
5. **[SUPERSEDED]**: The historical ADR remains visible, with a link to its replacement rather than silently editing past rationale.

**Important source reconciliation:** Step 2 UC-25's single-Material-Request wording is narrower than the approved multi-request sourcing rule. Some Step 2 Supplier Project visibility wording is broader than D06. Follow D01–D06 and fix the older documents separately. Exact status enums/transitions, monetary precision and administrator exceptional access remain open even if a stack is selected.

## 1. Architecture drivers and non-negotiable constraints

| Driver                                               | Origin                         | Consequence for architecture                                                               |
| ---------------------------------------------------- | ------------------------------ | ------------------------------------------------------------------------------------------ |
| 14 functional modules, 5 roles                       | Approved Step 2                | Do not drop workflow modules or invent new actor privileges.                               |
| Web and Mobile applications                          | Approved Step 2                | Both are meaningful clients of one backend-controlled business system.                     |
| Locally runnable end-to-end evaluation               | University/project requirement | Web, Mobile, API and database must be demonstrable without mandatory paid cloud services.  |
| Two developers and a constrained graduation schedule | Project delivery context       | Prefer fewer runtime units, standard tools, clear documentation and testable transactions. |
| 30-entity logical model                              | Step 3                         | Choose migrations compatible with existing model; additions require change control.        |
| Strict tenant and supplier separation                | D06                            | Every query/command must enforce organization AND concrete resource access.                |
| Sourcing, approval, PO and receiving correctness     | D01–D05                        | Relational transactions, constraints and concurrency-safe operations are critical.         |
| Both clients share contract                          | Step 4.0–4.3 proposal          | Publish a single API contract and predictable errors.                                      |

### 1.1 Approved Step 3 invariants — **NOT** new ADRs

- **D01:** Approved Material Requests are immutable; new requirements use new approved requests.
- **D02:** Draft RFQ sourcing is not an effective reservation; issue/cancel allocation is transactional. Cancellation releases allocations only if there is no linked PO and preserves `RFQItemSource` history.
- **D03:** One ISO 4217 currency per RFQ, frozen after issue; quotes/POs inherit it; no automatic FX conversion.
- **D04:** Backend-enforced core state machines, but exact enum codes/transition edges are not fully approved.
- **D05:** At most one confirmed receiving snapshot per DeliveryItem; Site Engineer confirms; confirmed snapshot cannot be silently changed.
- **D06:** Supplier access is restricted to explicitly invited/owned procurement records and authorized conversations; an RFQ invitation grants no general Project membership.
- One RFQ belongs to one Project, may consolidate approved items from multiple requests in that Project, and may produce multiple POs, each with one Supplier. `RFQItemSource` remains the **sole** persisted RFQ-to-request provenance link. **No `RFQMaterialRequest`.**

## 2. Decision summary — candidate technical baseline

| ADR     | Subject                    | Recommendation                                                 | Status                      | Blocking condition                                              |
| ------- | -------------------------- | -------------------------------------------------------------- | --------------------------- | --------------------------------------------------------------- |
| ADR-001 | Architecture style         | Modular Monolith + Layered Architecture                        | **PROPOSED**                | Agree module boundaries and local run                           |
| ADR-002 | Backend                    | ASP.NET Core Web API on .NET 10 LTS                            | **PROPOSED — SELECTED**     | Local .NET SDK, API, and EF Core/PostgreSQL validation pending  |
| ADR-003 | Web                        | React + JavaScript, Vite-based SPA                             | **PROPOSED**                | Validate browser UX/auth, routing and forms                     |
| ADR-004 | Mobile                     | Flutter, Android-first demonstration                           | **PROPOSED**                | Test physical-phone LAN and secure token storage                |
| ADR-005 | Database + ORM             | PostgreSQL + EF Core + compatible Npgsql provider              | **PROPOSED**                | Provider compatibility and schema parity verified               |
| ADR-006 | Shared API                 | REST/JSON + OpenAPI, versioned path `/api/v1`                  | **PROPOSED**                | OpenAPI contract and behavior approval                          |
| ADR-007 | Authentication             | PostgreSQL opaque sessions; Web cookie / Mobile bearer         | **ACCEPTED 2026-10-24**      | Backend implemented; evidence under ADR-007; [contract](AUTHENTICATION_SESSION_CONTRACT.md) |
| ADR-008 | Authorization              | Backend policy + resource checks + scoped data access          | **PROPOSED implementation** | Admin exception/access and revocation semantics **OPEN**        |
| ADR-009 | Local deployment           | Native runnable components; Compose optional repeatability aid | **PROPOSED**                | Demonstrated non-cloud local workflow                           |
| ADR-010 | Transactions + concurrency | DB transactions and guarded critical commands                  | **PROPOSED implementation** | Exact locking, retry/idempotency, monetary precision **OPEN**   |
| ADR-011 | Messaging/notifications    | Persist existing in-app messages/notifications; polling-first  | **PROPOSED**                | Provider/retry choice and data-model change review              |
| ADR-012 | Attachments                | Optional local private storage adapter                         | **PROPOSED / CONDITIONAL**  | Confirm scope, metadata model and access model                  |
| ADR-013 | CI/CD                      | GitHub + PR checks + GitHub Actions                            | **PROPOSED**                | Team branch policy, reproducible tests and secrets              |
| ADR-014 | Observability + backup     | Structured server logs + local DB backup/restore               | **PROPOSED**                | Sensitive logging, retention and audit storage **OPEN**         |
| ADR-015 | Hosting + offline          | Cloud optional; no offline write/sync assumption               | **PROPOSED**                | Scope/team approval for any additions                           |

### 2.1 Reference technology stack (NOT YET LOCKED)

```text
Web:       React + JavaScript + Vite
Mobile:    Flutter (Android-first locally; iOS only if toolchain available)
                 |          |
                 +---- REST/JSON API ----+
                                      |
Backend:   ASP.NET Core Web API (.NET 10 LTS)
           API -> Application -> Domain <- Infrastructure
           Modular Monolith; RBAC + resource authorization
                                      |
Database:  PostgreSQL + EF Core migrations + compatible Npgsql
Optional:  Native localhost run; Docker Compose; email/push adapter
Quality:   GitHub PRs + GitHub Actions + API/DB/authorization tests
```

**Why this default:** It is maintainable, suited to relational business rules and a two-person team, supports policy-oriented backend authorization, and separates a responsive web interface from a mobile-specific user experience. **The team has not yet supplied measured proficiency in C# versus JavaScript; therefore backend selection cannot honestly be final.**

## 3. ADR-001 — Modular Monolith with layered components

**Status:** PROPOSED  
**Context:** Procurement stages frequently need consistent transactional updates; a two-person team must debug and deploy locally.  
**Options:** (A) Modular monolith, (B) microservices, (C) unstructured single-layer application.  
**Recommendation:** **A**, one backend deployment with internal logical modules; four architectural responsibilities: API, Application, Domain, Infrastructure. Web, mobile, database are separate C4 runtime containers, not backend microservices.  
**Consequences:** Lower operations burden, easier transaction management, but module boundaries require enforced dependency rules. Modules must not become independent deployables by accident.  
**Verification:** Component graph has no unauthorized direct UI→DB connections; a local boot path works; D02 and D05 integration tests run through one API and DB.  
**Refs:** `ARCHITECTURE_BASELINE.md` §§2–5; `CONTAINER_AND_COMPONENT_DESIGN.md`.

## 4. ADR-002 — Backend framework selection

**Status:** PROPOSED — ASP.NET Core / C# (.NET 10 LTS) selected on 2026-10-11; technical validation pending.

**Selected Technology:** ASP.NET Core Web API with C# on .NET 10 LTS.

**Decision Rationale:** The framework provides dependency injection, modular application design, policy-based authorization, and integration with Entity Framework Core. It is suitable for BuildPro's multi-organization business workflows and transaction requirements.

**Decision Evidence:** Backend selection confirmed on 2026-10-11. Local prototype and compatibility tests have not yet been executed.
**Context:** The backend performs tenant-aware commands, authentication, transactional allocations, approvals, quotation comparison, purchase orders and receiving.  
**Options:**

| Criteria                 | ASP.NET Core / C#                                     | NestJS / JavaScript                                                 |
| ------------------------ | ----------------------------------------------------- | ------------------------------------------------------------------- |
| Modules and layering     | Built-in DI, common application layering              | Modules, DI and decorators align with modular organization          |
| Authorization            | Policy and resource-based handler ecosystem           | Guards/interceptors plus application-level resource checks          |
| Database choice          | EF Core with a version-compatible PostgreSQL provider | Prisma/TypeORM/other ORM; transactions still require careful design |
| One web+backend language | C# backend, TS web                                    | TS web and TS backend                                               |
| Learning cost            | Dependent on C# experience                            | Dependent on Node/TS experience                                     |
| Risk for this team       | Unmeasured until spike                                | Unmeasured until spike                                              |

**Recommendation:** ASP.NET Core Web API **on .NET 10 LTS**, _provided_ the team can complete the proof below without slowing delivery. The official .NET support policy lists .NET 10 as LTS, supported into November 2028; avoid selecting near-end-of-support versions by inertia.  
**Fallback rule:** If the same proof is materially quicker and safer in NestJS, adopt NestJS instead and revise ADR-002, ADR-005 (ORM), security examples, deployment runbook and CI. Do **not** maintain two production backend stacks.

**Proof-of-technology (one small vertical slice, same evaluation rubric):**

1. Create a Web API with health check and real PostgreSQL migration.
2. Authenticate a test user with two roles but restricted membership.
3. Implement one buyer-only record GET and one Supplier denial using DB-backed resource checks.
4. Implement one transaction-safe RFQ issue command against a simplified fixture.
5. Run at least one integration test and startup from the teammate's workstation.
6. Record time-to-implement, blocker count, clarity of failures and maintainability; reviewers select the stack.

**Rejected for MVP:** Mixing classic ASP.NET Framework and ASP.NET Core; splitting transactions into new microservices.  
**Evidence:** Prototype results **NOT RUN**.  
**Refs:** Step 4.0–4.5; [Microsoft .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy); [ASP.NET Core policy-based authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/policies?view=aspnetcore-10.0).

## 5. ADR-003 — Web client

**Status:** PROPOSED  
**Context:** The browser interface serves operational users, not only administrators, including tables, comparison screens and multi-step forms.  
**Options:** (A) React + JavaScript, (B) Angular, (C) Flutter Web.  
**Recommendation:** **React + JavaScript** as a client-side operations application, with **Vite** as the initial build tool unless the team establishes server-rendering/SEO requirements. React's official documentation supports creating client apps with Vite; this recommendation is not a claim that Vite is required by Step 2.  
**Consequences:** Independent responsive web UI with strongly typed API DTOs; its routing, query-cache and form libraries must be chosen and pinned during implementation planning. No direct database access.  
**Verification:** Manager approval screen, Procurement RFQ screen, Supplier restricted view and Site Engineer receiving screen call the same API contract; protected routes do not replace server authorization.  
**Refs:** Step 2 `MODULES.md`; `API_CONTRACT_PLAN.md`; [React guidance](https://react.dev/learn/build-a-react-app-from-scratch).

## 6. ADR-004 — Mobile client

**Status:** PROPOSED  
**Context:** Site receiving, project awareness, procurement and supplier tasks need mobile access and an end-to-end local demo.  
**Options:** (A) Flutter, (B) React Native, (C) mobile-responsive web as sole mobile deliverable.  
**Recommendation:** **Flutter**, Android-first for an available device/emulator, sharing the REST/OpenAPI contract—not business logic implemented separately. iOS delivery requires an available compatible build/signing environment; do not promise an iOS release without checking it.  
**Consequences:** Separate Dart client and lifecycle, plus secure mobile credential handling. Both client channels keep their meaningful approved role workflows; no unapproved offline writes.  
**Verification:** Login, role-appropriate list/detail, actual permitted action and denied Supplier action over authorized LAN, including app restart and expired session handling.  
**Refs:** `ARCHITECTURE_BASELINE.md` §1; `DEPLOYMENT_VIEW.md`; [Flutter platform support](https://docs.flutter.dev/platform-integration).

## 7. ADR-005 — Relational database, mapping and migrations

**Status:** PROPOSED; provider validation **OPEN**  
**Context:** Approved 30-entity logical model, source allocation concurrency, receipt immutability, foreign keys and transaction requirements.  
**Options:** (A) PostgreSQL, (B) SQL Server. Both can support required relational integrity; choose based on local tools, team skill and ORM compatibility, not preference alone.  
**Recommendation:** **PostgreSQL**, schema managed via **EF Core migrations** if ADR-002 chooses ASP.NET Core. Select a **matching EF Core/Npgsql provider major release** and test it; Microsoft explicitly warns that provider compatibility is version-specific. Npgsql publishes a 10.0 EF provider, but package versions should be pinned only after resolving the local environment and smoke test.  
**ORM alternative:** If NestJS is selected, choose and document one compatible JavaScript ORM/migration tool; do not copy EF-specific decisions blindly.

**Hard invariants:**

- Preserve **30** domain entities, required foreign-key semantics, UUID identifiers and D03 `RFQ.currency_code` (field, not new entity).
- No `RFQMaterialRequest`, `MaterialRequestRevision`, generic `Award` or new persistent audit/idempotency table without approved Step 3 design change.
- Fixed-precision money, exact decimals and integer/decimal quantities must not use floating point for authoritative totals.
- DB constraints plus backend rules and transaction boundaries; ORM change tracking alone is not sufficient for cross-row invariants.

**OPEN sub-decisions:** `DECIMAL(p,s)` precision/rounding; source allocation locking/serialization; migration naming; reset/seed policy; provider-version compatibility; unique-index conventions.  
**Verification:** ERD↔migration parity review; same-project sourcing; over-allocation race test; cancellation no-PO constraint; unique receipt confirmation race test; zero-knowledge Supplier access test.  
**Refs:** `docs/design/DATABASE_RULES_AND_CONSTRAINTS.md`; [EF Core providers](https://learn.microsoft.com/en-us/ef/core/providers/); [Npgsql EF provider](https://www.npgsql.org/efcore/); [PostgreSQL locking](https://www.postgresql.org/docs/current/sql-select.html).

## 8. ADR-006 — Shared API and evolution

**Status:** PROPOSED  
**Context:** Web and mobile need one compatible contract while business status transitions require named commands.  
**Options:** (A) REST/JSON with OpenAPI, (B) GraphQL, (C) separate contracts per client.  
**Recommendation:** **A**, REST/JSON, `/api/v1`, OpenAPI 3.x as the authoritative generated/reviewed contract when implemented.  
**Conventions proposed:** UUID resource IDs; UTC timestamps; safe `401/403/404/409/422` mapping; predictable paginated filtered collections; named transitions such as `POST .../issue` rather than client-editable `status`; decimal strings for prices/quantities if accepted by API review.  
**Verification:** Contract generation and validation; backward-compatible resource DTO checks; end-to-end command and forbidden-field tests.  
**OPEN:** Exact filter syntax, pagination maximums, error envelope, status-code details, decimal serialization, API URL/CORS strategy and idempotency policy.  
**Refs:** `API_CONTRACT_PLAN.md` §§2–11.

## 9. ADR-007 — Authentication and session lifecycle

**Status:** ACCEPTED — explicit team decision requested/approved by the project requester on **2026-10-24** in the BuildPro Codex conversation. **Implementation: backend implemented; [executed evidence](../implementation/AUTHENTICATION_VERIFICATION.md).** Owner: Issue [#11](https://github.com/BuildPro-Team/BuildPro/issues/11), assigned to `alaa452`; other-developer review/CI pending. This is decision evidence, not a claim that both contributors/supervisor have reviewed code or that runtime tests passed.

**Context:** One ASP.NET Core modular monolith serves React Web and Flutter Mobile with current-account, organization and resource authorization. Two developers need reliable committed revocation without a distributed token infrastructure.

**Options considered:** JWT access credentials plus rotating refresh tokens; opaque PostgreSQL sessions. Earlier Step 4 JWT/BFF/hosted-identity suggestions were proposals, never accepted decisions. They are replaced here without treating them as implemented history.

**Decision:** Backend-owned first-party **opaque server-side sessions backed by PostgreSQL**. React uses a Secure/HttpOnly host-only cookie with explicit CSRF protection; Flutter uses an opaque bearer secret in OS-backed secure storage. No JWT/refresh-token family or additional backend service. Generate 256 random bits and persist only a SHA-256 verifier. Reuse the existing Identity entities/password hashing; current roles/organization and resource scope remain authoritative.

**Lifetime and writes:** Configurable initial 30-minute idle / 8-hour absolute expiry; one technical session table. Validate current session/identity from the primary on every protected request. A configurable initial **60-second conditional activity-write interval** avoids writing on every request; conservative persisted activity can expire a session up to that interval early, never late. Absolute expiry is never extended.

**Revocation:** Logout revokes the presented session. Persisted password/role/user-status changes and organization deactivation revoke affected sessions in the same transaction. New validations after commit reject old sessions; requests already authorized are subject to the documented in-flight boundary. Reactivation never revives sessions. Login/invalidation share the documented parent-to-session lock order and recheck state before issuance.

**Consequences:** One indexed session store, explicit CSRF/transport binding and straightforward current-state checks; database reads/availability remain on the protected path. Throttled writes and no positive cache preserve revocation. Short inactivity periods can inconvenience site users; defaults are configurable, not a claim of human-presence detection. JWT cross-service verification advantages are unnecessary for this slice.

**Schema boundary:** Exactly one approved technical `authentication_sessions` extension, separately documented; the 30-entity/164-field business model and D01–D06 are unchanged. PR #14 authorized documentation only; the subsequent explicit Issue #11 assignment authorized backend implementation and isolated disposable-database verification.

**Contracts/evidence:** [Lifecycle, API, CSRF, rate limits and concurrency](AUTHENTICATION_SESSION_CONTRACT.md), [technical table](../design/AUTHENTICATION_SESSION_SCHEMA.md), [Issue implementation plan and acceptance matrix](../ai/plans/11-authentication.md). Decision approval is recorded here; backend unit/API/PostgreSQL and migration evidence is recorded separately in the [verification report](../implementation/AUTHENTICATION_VERIFICATION.md). Human review/CI and separately scoped client device verification are still required. Client screens/storage-package selection and authenticated HTTPS demo setup remain separately scoped work; provisioning/recovery/MFA endpoints are excluded.

**Related:** SEC-02 resolved as a design choice; SEC-06 session consequences resolved, broader governance still OPEN; API-O01 and DEP-O05 retain only their residual operational/provisioning dependencies. No unrelated ADR or administrator/resource exception is accepted.

## 10. ADR-008 — Authorization and organization isolation

**Status:** PROPOSED implementation enforcing **APPROVED D06**  
**Context:** Multi-role accounts and two organization types (construction companies and supplier organizations) share one backend without sharing unrestricted records.  
**Recommendation:** Backend checks authenticate actor, resolve current organization membership and role, validate Project/record ownership or invitation, apply explicit operation policy, and constrain DB lookups **before** returning data. Consider ASP.NET Core resource authorization handlers if ADR-002 is selected; NestJS implementation must give equivalent protection.  
**System Administrator:** Platform configuration/account administration **does not imply blanket access to tenant commercial records**; any break-glass support-access mechanism requires an explicit approved policy, logging and retention.  
**Tests:** Invited Supplier cannot read buyer Projects or competitor quotes; uninvited Supplier denied; revoked invitation handled per approved lifecycle; multiple roles do not bypass tenant boundaries; non-member Project access denied.  
**OPEN:** Support exception semantics (SEC-01), supplier invitation closure/revocation (SEC-04/05), role-assignment governance and Step 2 permission refinements (SEC-06/08/12).  
**Refs:** D06; `SECURITY_AND_AUTHORIZATION.md`; `docs/ROLE_PERMISSION_MATRIX.md`.

**Project refinement — 2026-10-27:** [Issue #22 requester approval](https://github.com/BuildPro-Team/BuildPro/issues/22#issuecomment-6449753366) settles Project scope/lifecycle/member policies through the [Project contract](../design/PROJECT_MANAGEMENT_CONTRACT.md). SEC-12 remains open only for the separate Task refinements. This does not mark the entire ADR-008 or unrelated administration/supplier policies accepted.

## 11. ADR-009 — Local deployment and developer environment

**Status:** PROPOSED  
**Context:** The complete stack must start and run locally for university evaluation, including testing on a physical phone.  
**Recommendation:** **Native startup first** (documented commands for database/API/Web and mobile build), with **Docker Compose as an optional reproducibility enhancement** for DB and optionally API/Web. Containers are not the same as C4 logical containers; Docker is not mandatory to satisfy the architecture.  
**Environment rules:** Secrets via ignored environment files/user secrets; DB private to host/local network as appropriate; API listening on explicit interface for authorized phone tests; development CORS allowlist; health endpoint; demo seed dataset with no real personal/commercial information.  
**OPEN:** Exact ports, host names, LAN/HTTPS certificate, Compose file, deployment scripts and browser-origin layout.  
**Verification:** Fresh clone → migrate → start Web/API/DB → run mobile emulator/device → demonstrate procurement and receiving without cloud account. Record actual commands in `DEPLOYMENT_VIEW.md` after chosen stack runs.  
**Refs:** `DEPLOYMENT_VIEW.md` §§2–7.

## 12. ADR-010 — Critical transactions and safe retries

**Status:** PROPOSED pattern; details **OPEN**  
**Context:** RFQ issue and cancel, PO creation and receiving can be corrupted by concurrent calls or an interrupted network retry.  
**Recommendation:** DB-backed **atomic commands** with application domain validation, guarded transactions, required uniqueness checks, and a deterministic strategy for conflicts. For sourcing, lock/check eligible source rows during issue; draft source rows must not count as effective reservations. Cancel only when no PO exists. For receiving, reject second confirmations atomically.  
**Design note:** `SELECT ... FOR UPDATE`, unique constraints and transaction isolation are possible tools, not an unproven guarantee; the chosen transaction strategy must be tested against two simultaneous callers.  
**OPEN:** Command-retry/idempotency key semantics, where deduplication evidence is held, optimistic concurrency fields, PO/award timing and money rounding. **Do not create a new `IdempotencyRecord` entity** without approved schema change.  
**Verification:** 2 parallel RFQ issue attempts; concurrent cancel/new issue; second receiving attempt; duplicated PO create; lost response then retry with reconciliation.  
**Refs:** D02/D05; `API_CONTRACT_PLAN.md` API-O04–O06; PostgreSQL transaction and locking documentation.

## 13. ADR-011 — Messaging, notifications and integrations

**Status:** PROPOSED  
**Context:** Messaging and notifications are approved functional modules; email/push are optional transports.  
**Recommendation:** Retain in-app messaging and in-app notification views backed by **existing** Step 3 entities. Start with periodic REST fetch for new items; consider SignalR/WebSocket only after measuring UX needs. Optional email/push should run through adapters and must not roll back a successfully committed business transaction because a provider is unavailable.  
**OPEN:** Polling interval, provider, post-commit dispatch/retry semantics, content retention and delivery guarantees. If durability requires an outbox/new table, raise a Step 3 change request rather than introducing an unseen 31st entity.  
**Verification:** RFQ issued successfully during simulated email failure; supplier may not access unauthorized conversation; alerts reconcile after reconnect.  
**Refs:** `ARCHITECTURE_BASELINE.md` §§3–5; `DEPLOYMENT_VIEW.md` DEP-O09; `SECURITY_AND_AUTHORIZATION.md` SEC-05/07.

## 14. ADR-012 — Files and attachments

**Status:** CONDITIONAL PROPOSAL; exact MVP treatment **OPEN**  
**Context:** Some use cases mention notes/images/documents; optional object/file storage was described in Step 4, not selected as an infrastructure provider.  
**Recommendation:** If required by verified MVP use cases, define a backend-controlled **private storage adapter** with locally runnable file storage first. Treat all file reads as resource-authorized operations; validate type/size, sanitize filenames, use non-guessable keys and avoid public unscoped URLs.  
**Before implementation:** Confirm which entities reference attachments, where metadata is stored, permission inheritance, max sizes, retention and backup scope. No extra entity/table or public cloud service without design approval.  
**Verification:** Unauthorized Supplier file fetch fails; allowed Site Engineer upload/read works after restart; backup/restore includes both binary content and needed metadata.  
**Refs:** `SECURITY_AND_AUTHORIZATION.md` SEC-11; `DEPLOYMENT_VIEW.md` DEP-O07.

## 15. ADR-013 — Version control and CI/CD

**Status:** PROPOSED  
**Context:** GitHub use is mandatory; shared project collaboration and reproducible reviews are important for two developers.  
**Recommendation:** One repository with reviewable, topic-focused branches and PRs. **GitHub Actions** can run lint, formatting, compile, unit tests, backend integration tests against PostgreSQL, migration checks and contract validation. Secret scanning and dependency audit should be enabled where available.  
**Merge gate proposal:** No PR to `main` without updated documentation when architecture changes, passing build/tests and one teammate review when practical. A single coherent commit or a small set of meaningful commits is fine; committing after every line is not necessary.  
**OPEN:** Required reviewer count based on actual plan capabilities, workflows, test thresholds, artifact retention and secret management.  
**Verification:** Check an intentional failing test blocks the pipeline; prove API and web/mobile smoke jobs run; record the green CI run on the PR.  
**Refs:** University GitHub requirement; `DEPLOYMENT_VIEW.md` §§9–10 and DEP-O10.

## 16. ADR-014 — Operational logs, audits, recovery

**Status:** PROPOSED baseline; retention/storage **OPEN**  
**Context:** Approval, quotation, cancellation, delivery and authorization denials require diagnosis without leaking confidential bids.  
**Recommendation:** Structured server logs with request correlation IDs, safe operational metadata, redacted secrets and no quotation payload dumps by default. Define **business activity traceability** using existing approved data where available; do not assume a persisted `AuditLog` entity. Back up the local DB and run an actual restore test before demo.  
**OPEN:** What is retained, who can view it, log retention period, separate audit storage and recovery targets (RTO/RPO). New persisted audit infrastructure needs model approval.  
**Verification:** Unauthorized request logged without disclosing Supplier A's price to Supplier B; DB restore restores test records and all approved constraints.  
**Refs:** `SECURITY_AND_AUTHORIZATION.md` SEC-07; `DEPLOYMENT_VIEW.md` DEP-O08.

## 17. ADR-015 — Cloud hosting and offline mobile policy

**Status:** PROPOSED  
**Context:** Remote hosting is desirable but not a substitute for local operation, and offline sync adds conflict/receiving complexity.  
**Recommendation:** Local-first demonstration; choose an optional hosted deployment only after all local features are stable and privacy/cost controls are understood. **No offline authoritative writes or automatic sync in MVP by default**; offline-friendly read-only UX, if desired, is a later explicit scope choice.  
**OPEN:** Provider, budget, data jurisdiction, public URL, TLS certificate, availability requirements, offline expectations.  
**Verification:** A complete demonstration works with external Internet disconnected but internal LAN functioning where required; optional hosting does not become a single point of failure for grading.  
**Refs:** `DEPLOYMENT_VIEW.md` DEP-O11/DEP-O14; university local-environment requirement.

## 18. Open decision register — must not be misreported as closed

### 18.1 Blocking business/authorization decisions

| Blocker | Source(s)            | Needs explicit decision                                             | May safely proceed?                                            |
| ------- | -------------------- | ------------------------------------------------------------------- | -------------------------------------------------------------- |
| BIZ-01  | D04, SEC-03, API-O02 | Final exact state enums and actor/edge guards                       | Read-only APIs and unrelated UI only; not transition endpoints |
| BIZ-02  | API-O03, SEC-09      | Whether submitted quotations can be modified/withdrawn, and by when | Draft quotation work only                                      |
| BIZ-03  | API-O04, Step 3      | Award selection persistence and PO draft-vs-issued timing           | Read-only quotations and basic DTOs                            |
| BIZ-04  | API-O08, SEC-10      | Receiving correction/dispute, post-issue PO amendments/cancellation | Normal one-time confirmation only under D05                    |
| BIZ-05  | SEC-01, API-O07      | Explicit admin tenant-data exception/break-glass policy             | Support account admin without commercial data reads            |
| BIZ-06  | SEC-04/05            | Invitation revocation/closure and messaging history retention       | Active invitation checks; no guessed post-revocation semantics |
| BIZ-07  | SEC-08/12, API-O13   | Catalog ownership, Task edits, Project role-scope wording           | Noncontroversial read-only pages                               |
| BIZ-08  | API-O11/12           | Sync outdated Step 2 UC-25 and Supplier Project permission text     | Apply approved Step 3 D02/D06, track doc fix                   |

### 18.2 Blocking technical decisions

| Blocker | Source(s)                   | Needed before                                                                                      |
| ------- | --------------------------- | -------------------------------------------------------------------------------------------------- |
| TECH-01 | ADR-002/005, DEP-O01/06     | Choose backend+ORM+DB versions and run schema spike before real migrations                         |
| TECH-02 | SEC-02/06, API-O01, DEP-O05 | ADR-007 session choice ACCEPTED; implement/verify contract, provisioning and HTTPS/storage operations before demo; broader governance remains OPEN |
| TECH-03 | API-O05/06, DEP-O12         | Money DECIMAL precision/rounding, command concurrency and idempotency before RFQ/PO/receipt writes |
| TECH-04 | API-O10/15, DEP-O03/04      | Publish exact OpenAPI path/errors/paging, CORS, network origin and docs conventions                |
| TECH-05 | DEP-O02/11/14               | Local run scripts/Compose decisions, optional cloud, offline policy                                |
| TECH-06 | SEC-07/11, DEP-O07/08/09    | Audit, attachment retention/metadata, notification transport                                       |
| TECH-07 | DEP-O10, API-O09            | CI run policy; final delivery state actor permissions and semantics                                |

**Treatment of unknowns:** Deliberately define an MVP exclusion or a restricted operation where business approval has not been granted. An ADR can choose _how_ a known rule is implemented; it cannot invent the rule.

## 19. Decision acceptance process

**Single review board:** Project team (both contributors), with supervisor review where needed. Use one PR for coherent Step 4.6 updates rather than repeatedly merging contradictory partial drafts.

**Acceptance workflow:**

1. **Read the sources** and check changed business assumptions against D01–D06 and 30-entity model.
2. **Run the backend candidate proof** in ADR-002 and version-compatibility check in ADR-005 on an actual local workstation.
3. **Confirm the choices** (accept/reject individual ADRs); record owner, date, proof or reason; update this register's status cells.
4. **Close security and business blockers** with an approved policy/addendum; do not fill holes using implicit framework defaults.
5. **Update** API, Security, Deployment, and Component Design with selected stack's actual commands/naming and attach the first reviewed OpenAPI draft.
6. **Architecture Audit:** check source traceability, diagrams, DB consistency and local demo proof, then merge only after gate passes.

### 19.1 Copyable per-ADR decision record template

```text
ADR ID:
Title:
Status: PROPOSED | ACCEPTED | REJECTED | SUPERSEDED
Decision date: (blank until approved)
Owner and reviewers: (fill after review)
Context and options considered:
Chosen option and rationale:
Business-rule and security impact:
Consequences and trade-offs:
Evidence / prototype link:
Related ADRs / source documents:
Supersedes / superseded by: (if applicable)
```

### 19.2 Acceptance evidence checklist

- [ ] Team has verified skill/toolchain compatibility and accepted each chosen ADR explicitly.
- [ ] A single compatible backend + ORM + database version set is tested locally (not merely named).
- [ ] Web and Mobile both connect to the same local API with actual selected auth transport.
- [ ] Data-model migrations match approved ERD/Dictionary; no additional unapproved entities.
- [ ] D01–D06 negative and concurrency tests are planned and the critical ones executed with recorded evidence.
- [ ] D04 exact statuses/edges and admin/Supplier access exceptions are resolved or affected endpoints withheld.
- [ ] API, Security and Deployment documents are synchronized with **accepted** technical selections.
- [ ] System Context, C4 component and deployment Mermaid diagrams render in repository view.
- [ ] Documentation conflicts (UC-25, Supplier Project wording) have fixes or tracked issues.
- [ ] CI test results, local demo runbook, and supervisor/team sign-off recorded.

**Review outcome:** Most Step 4 ADRs remain proposals. ADR-007 alone is ACCEPTED by the explicit 2026-10-24 decision above; backend authentication implementation/local test evidence is linked under ADR-007; human review/CI remain separate gates. Historical draft outcomes and unchecked proof gates do not imply runtime validation or a human-performed merge.

## 20. Official technology references (context, not BuildPro approval)

- .NET supported releases and LTS policy: https://dotnet.microsoft.com/en-us/platform/support/policy
- ASP.NET Core resource/policy authorization: https://learn.microsoft.com/en-us/aspnet/core/security/authorization/policies?view=aspnetcore-10.0
- React client app tooling: https://react.dev/learn/build-a-react-app-from-scratch
- Flutter supported platforms: https://docs.flutter.dev/platform-integration
- EF Core provider compatibility: https://learn.microsoft.com/en-us/ef/core/providers/
- Npgsql EF Core provider: https://www.npgsql.org/efcore/
- PostgreSQL SELECT/locking: https://www.postgresql.org/docs/current/sql-select.html
- GitHub Actions: https://docs.github.com/en/actions
- Docker Compose: https://docs.docker.com/compose/

---

**Required review gate:** Approve or explicitly reject the candidate ADRs, resolve/block unsafe unknowns, and then run a **Step 4 Final Architecture Audit**. Only after that should BuildPro begin scaffold, migrations, and implementation against a selected stack.
