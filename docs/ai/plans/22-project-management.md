# Issue #22 — Project Management

Owner for this foundation: task feature owner; shared DbContext/snapshot/docs have one implementation owner. Human security/migration review remains required.

## Approval and scope

[Requester approval](https://github.com/BuildPro-Team/BuildPro/issues/22#issuecomment-6449753366), 2026-10-27, accepts the seven Step 2 decisions. Baseline: verified remote main ffe7b0b09e02ae7852cc63ee9c17a2717273b213. Worktree: feature/22-project-management; original checkout's seven edits are excluded.

The historical Step 3 assignment implemented Milestones A/B only: approved contracts, Project/ProjectMember Domain, PostgreSQL mappings/migration, guarded persistence commands, tests and evidence. No controllers, Project API exposure, React or Flutter screens. Issue remains open. No final full-feature PR in this step.

Current milestone: Step 6 Flutter; prior Web evidence is in [React Knowledge Pack](../../implementation/PROJECT_MANAGEMENT_REACT.md). Native Flutter verification is a completion gate. Earlier scope/results below are historical checkpoints.

## Plan and acceptance

1. Record approved domain/database/API contracts, preserving D01–D06/SEC-08 and the eight logical fields.
2. Domain: exact Unicode policy, UUIDv7/UTC, ACTIVE→COMPLETED, completed rename denial, eligible same-org members, creator enrollment.
3. Persistence: restrictive FKs/composite membership key, checks/indexes, shadow xmin; transactional Manager commands, current identity checks and deterministic Organization→Users→Project locks.
4. Generate additive migration after Catalog baseline; review PostgreSQL SQL and snapshot. Update explicit disposable-test cleanup and migration-count regressions.
5. Unit tests plus owned isolated PostgreSQL 18 tests: fresh apply, baseline upgrade, parity, constraints, negative eligibility, rollback and stale/concurrent updates/removals. Run existing Auth/Catalog regressions.
6. Verify scoped formatting, documentation links/AI checks, task-only diff and original fingerprints. Commit/push only feature branch; useful Issue evidence update; no merge/Issue close.

## Boundaries, dependencies and rollback

API resource authorization/query/pagination services and client auth hooks follow in Step 4 and later; persistence Manager command checks do not prove endpoint authorization. Member ETag data must reach both clients through the future roster contract.

Toolchain must match global.json; task-local SDK only, no global changes. EF tooling/test targets must be explicitly owned disposable buildpro_test_* PostgreSQL 18 databases with checked cluster identity/owner/isolation. Never touch buildpro_dev.

One migration owner; reverify main before generation/publish, preserve applied migrations and regenerate only this task's unmerged migration if needed. Additive schema rollback must preserve created Project data: prefer forward fixes after data exists; no routine destructive Down.

## Progress

### Step 6 — Flutter implementation

Authorized continuation at e7ea7d7; clean existing feature worktree, remote main ffe7b0b, Draft PR #24/open Issue #22. All prior Step 5 workflows now completed successfully, including native Mobile. Original seven fingerprints unchanged. Issue #21 remains open with no coordination comments; its published feature/21-material-catalog-web branch also extends shared fixture Program.cs/start.py and CI. Preserve its Web work and keep Project seeds in a separate additive native fixture; only a narrow existing Mobile CI invocation/timeout and runner extension are needed. This milestone owns Mobile app/routes/AuthController transport/gate, Project module/tests and the existing disposable native fixture/runner integration. One owner for these shared files; no automatic agents.

1. Extend the existing auth boundary with bearer-only cancellable resource requests, generation-safe 401 deletion and single-flight restoration. Keep secure-store origin binding and existing auth test contracts; no new dependency, cookie/CSRF or health adapter.
2. Put one AuthenticationGate above private navigation so routes do not restore independently. Reset private navigation/state across auth/lifecycle boundaries. Implement all nine adapters with strict DTO/revision/Unicode/query validation and safe errors.
3. Build Android list/create/detail/rename/complete and Manager roster/eligible/add/remove workflows, server-scoped read-only E/P and Supplier/Admin denial. Retain input and require explicit refreshed intent on 409/412/428, never replay writes. Reuse Material 3 theme/touch/keyboard semantics.
4. Add deterministic adapter/controller/widget auth-race/role/revocation/denial/conflict/navigation/320px-large-text tests, preserving existing auth regressions. Extend native integration fixture with synthetic buyer/denied/foreign users; verify actual HTTPS/API/PostgreSQL and Android secure storage/reopen/revoked-bearer flows in existing isolated CI emulator infrastructure.
5. Run pinned Flutter pub get/format/analyze/test, native runner redaction/deadline checks, native integration and current-head Backend/PostgreSQL/Web/Mobile/AI CI. Do not call widget tests native proof or claim success while pending. Update evidence/README/knowledge pack and A–M report, self-review, focused commits, normal feature push and existing Draft PR update; stop before Step 7/human review.

Local Step 6 checks: task-local Flutter 3.47.7/Dart 3.13.5 pub get, full format (38 files/0 changes), analyze (no issues) and **74 tests passed, 0 failures/skips**; native runner **8 tests passed**; additive C# fixture Release build **0 warnings/errors**. Native emulator/actual HTTPS acceptance and current-head CI conclusions are recorded in PR #24 and the Step 6 report after execution; no native pass is inferred from widgets. [Flutter Knowledge Pack](../../implementation/PROJECT_MANAGEMENT_FLUTTER.md) contains architecture, commands, safety and Step 7 handoff.

No production backend/API/schema/migration/Web or Task changes are planned. Only verified owned disposable fixtures may be migrated/seeded; original databases are never reset. Rollback is a reviewed Mobile/test-fixture revert without database Down. Native evidence is a Step 6 completion gate; blockers remain explicit, PR draft and Issue open.

### Step 5 — React Web implementation

Authorized continuation from published 0eda279 on feature/22-project-management. Remote main remains ffe7b0b, PR #24 remains open/draft; all Step 4 workflows now completed successfully. Original seven fingerprints are unchanged. Issue #21 remains open; no published matching branch/PR or coordination comments were found at this check. Catalog modules and its owner's worktrees remain outside this scope.

Shared-file ownership for this milestone: App.jsx, AppLayout.jsx, authApi.js, authSession.js/useAuthSession.js and scoped Web navigation/styles/test configuration are owned by this Project implementation. Keep the authenticated transport reusable for future Catalog consumption; no Catalog routes/screens, authentication redesign, backend/schema or Flutter changes are planned.

1. Extend the single auth-owned HTTPS cookie/CSRF transport and session-generation cancellation boundary. Add adapter/validation/race tests, retaining existing auth semantics and public health isolation.
2. Add small history navigation preserving authenticated deep links/back/forward. Build Project list/create/detail/rename/complete and Manager roster/eligible/add/remove with safe denial, pending, conflict and accessible confirmation states.
3. Add responsive feature styles using current tokens; verify 320/390/768/1024/1440px, keyboard/focus/dialog behavior and permission/read/error/identity races in Playwright synthetic fixtures.
4. Verify real browser → trusted HTTPS Vite proxy → actual Step 4 API → owned isolated PostgreSQL with synthetic Manager/E/P/denied identities. Keep certificates/keys/credentials in ignored owner-only fixture paths; never bypass TLS or CSRF.
5. Run npm ci/lint/unit/build/browser/auth regressions and real integration; review security/frontend/UX, update README/Knowledge Pack/evidence. Commit/push focused changes to the same feature branch, update draft PR #24 and inspect all required CI jobs. Keep Flutter pending, PR draft and Issue #22 open; never merge/auto-merge.

Step 5 verification: npm ci/lint/test/build passed; 43 individual Node tests, 42 full-suite browser cases all passed, zero skips/failures. Real Firefox → trusted HTTPS proxy → ASP.NET → fresh owned PostgreSQL 18 workflow passed all nine operations and role/resource denials. No backend production/schema or Flutter changes. [React Knowledge Pack](../../implementation/PROJECT_MANAGEMENT_REACT.md) contains commands, limits and Flutter handoff. Publication and current CI are reported in PR #24.

API contract, five/three logical persisted fields and existing migration sequence remain unchanged. Rollback is a reviewed Web feature revert; no database Down. Real integration is a completion gate, with blockers reported honestly.

### Step 4 — Backend APIs and resource authorization

Authorized continuation on the existing feature branch from 3eb978c. Remote main remains ffe7b0b; remote feature matches local HEAD, no divergence or existing Project PR. Original seven file fingerprints remain the safety baseline. No schema/client changes are planned.

1. Add Application query/result contracts and Project service validation/orchestration; retain the guarded command port.
2. Add authoritative scoped PostgreSQL reads in one repeatable-read snapshot per request, including count/items, current actor organization/roles and membership. Manager-only roster/selector excludes cross-tenant candidates.
3. Add the nine approved controller actions, strict request/query/body/conditional validation, safe errors, no-store and SessionActivity integration. Register real/unavailable adapters and service; preserve authentication transports.
4. Publish exact OpenAPI schemas/security alternatives/headers and structural tests. Add PostgreSQL-backed HTTP workflows, tenant/role/revocation, validation, auth transport and concurrency tests; preserve existing Auth/Catalog regressions and migration parity.
5. Run Release restore/build/all backend tests, scoped formatting, doc links/AI checks and full self-review. Preserve migrations and original checkout. Commit/push only the feature branch; post evidence; create a Draft PR to main explicitly pending React/Flutter and inspect CI. Never mark ready, merge or close Issue #22.

Shared files owned by this scoped implementation: Program.cs, Infrastructure dependency registration and this plan. No concurrent remote edits found. Database verification remains restricted to the verified private task-owned PostgreSQL 18 cluster. API rollback is a reviewed feature revert; no database Down is needed. Existing Step 3 evidence below remains historical.

Step 4 local verification: nine APIs, scoped services/queries, request/security/cache/activity boundaries and OpenAPI implemented. Final Release build: 0 warnings/errors. Full backend: 127 Unit + 182 Integration = 309 passed, 0 failed/skipped; existing Authentication/Catalog included. EF parity passed with no migration changes. [Backend Knowledge Pack](../../implementation/PROJECT_MANAGEMENT_BACKEND.md) records exact commands, corrections and client handoff. Publication follows final diff/doc/format/safety checks; Draft PR and CI remain separate gates.

2026-10-27: approval read; Git fetch and remote/local object verified; clean feature worktree created. Seven original modifications fingerprinted. Implementation and verification evidence will be recorded in the foundation Knowledge Pack.


2026-10-27 completion: approved contracts recorded; Domain and guarded persistence implemented; AddProjectManagement generated and PostgreSQL SQL reviewed. Final local result: 114 Unit + 137 API/PostgreSQL tests, 0 failures/skips; Release build 0 warnings/errors; model parity, new-file whitespace, AI validator/17 tests and local links pass. Self-review storage-error regression reproduced and fixed. Task-only publication follows; API/React/Flutter remain pending, no final PR in this step.


### Step 7.1 — audit remediation (2026-10-28)

Baseline: clean audited `1205ad9`, remote feature matches; main `ffe7b0b`; PR #24 remains Draft, Issue #22 Open. Original seven SHA-256 fingerprints match. Complete Step 7 report and current F1/F2/F3 source inspected. PR #25 remains Draft at `17f0027`; its five overlapping files are excluded from this correction.

Scope/order: bind Project dialogs to the existing authenticated private Navigator; add real-app widget boundary/interaction regressions and representative native coverage. Canonicalize validated Project/User UUIDs at the Web adapter boundary; test all affected operations, mismatched resources and uppercase browser deep links. Correct current documentation statuses while preserving historical evidence. No backend/API/schema/dependency changes.

Verification: Flutter pub/format/analyze/full tests and original four external reproductions; Web npm ci/lint/unit/build/browser; runner and AI checks, Markdown links, source/credential review and original fingerprints. Publish focused commits only to the existing feature branch; update Draft PR #24 and inspect new-head Backend/PostgreSQL/Web/Mobile/AI CI, including native execution. Same-row Web/Flutter smoke remains separately NOT VERIFIED unless an owned combined environment is available. Rollback is a focused code revert; no migration or data rollback. Human approval and combined #21/#22 tests remain separate gates; no merge or Issue closure.

Step 7.1 local evidence: Flutter pub get and 39-file formatting pass; analysis clean; 96 tests pass, including 22 dialog regressions. All four unchanged external audit reproductions now pass. Web npm ci/lint/test/build and 44 browser tests pass; 46 individual Node tests pass (npm test reports four file wrappers). One inherited health-hook lint warning remains. Eight native runner safety tests and AI structural/validator checks pass. Representative native completion lifecycle/member-dialog logout coverage is added for new-head CI. Final current-head CI/native and publication evidence belongs to the PR and Step 7.1 report, not the historical Step 3–6 runs above.


## Step 2.1 — shared native fixture compatibility (2026-10-29)

The explicit Docker Step 2.1 assignment owns a focused correction here: parse the common fixture as a structured JSON envelope, validate the required synthetic identity, preserve nested Catalog accounts/unknown fields, and append only the five Project identity fields. No Catalog-owned source, business API, schema/migration, application authentication or SDK pin changes. The initial fixture-only commit left the independently owned Android runner correction on Docker PR #27; the subsequent native failure below required a separate deliberate shared-runner backport.

The production fixture parser is linked into 20 unit regressions covering old flat/new nested inputs, preservation, malformed/missing/type-invalid values, synthetic boundaries, added identities and reused-state rejection. The existing CI ownership/version/data-directory/container proof remains; the real Project extension now rejects existing Project identities as well as Projects. Its CI orchestrator verifies original envelope fields survive and executes a second extension attempt, requiring rejection with identical fixture bytes and counts for all six affected tables before native tests.

Local parser tests: 20 PASS, no skips; ProjectMobileFixture Release build: PASS, zero warnings/errors. Fresh exact-head CI/native results remain separate gates. Prior feature evidence remains historical, and PR #24 stays Draft/Issue #22 Open. No merge or Issue closure.


### Native CI follow-up after fixture commit 348d433

Run 40910623433 passed fixture preservation/reuse guards, all 96 Flutter tests, Backend/Web and PostgreSQL 329 tests/parity, but native authentication timed out at 480s after APK installation with zero authentication body phases. Storage passed in 542s; Project native suite was not reached. Preserve this failed evidence separately. It does not demonstrate a parser or application authentication defect or establish the historical DDS cause.

The already independently verified Docker runner correction from 84af0ac is deliberately integrated in a separate Project runner commit, preserving Project's third suite/identity-redaction coverage and all original assertions, private fixture guards and deadlines. Both textual conflicts are resolved as a semantic union; no Docker application/infrastructure files are copied. Eighteen runner tests must pass before publication, followed by fresh exact-head CI. No TLS/DDS disablement, authentication changes or timeout increase.
