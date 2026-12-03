# Graduation MVP integration

The release branch starts at [Task Management PR #67](https://github.com/BuildPro-Team/BuildPro/pull/67), commit `ffb913e6650d771564a73d7f7b79b7d628431668`. At the release ancestry check, remote `main` was `2a8d400fd64483a07d7f996d50e91eb6342daf30`, an ancestor of that commit. The PR #67 baseline was 60 commits ahead and zero behind. Each feature PR head below was checked for ancestry. The release contains their original commits and the complete migration chain.

| Baseline | Included feature PRs |
| --- | --- |
| Already on main | #10 Identity, #15 Authentication API, #19 Authentication clients, #20 Catalog backend, #24 Projects, #25 React Catalog, #27 Docker, #29 Flutter Catalog, #46 Catalog search, #51 Android CI and #53 Supplier contract |
| Request and supplier foundation | #54 Material Requests, #55–#57 Supplier Catalog, #58 Approvals and #60 combined integration |
| Procurement and operations | #61 RFQs, #59 Quotations, #62 comparison and Purchase Orders, #63 shipments and receiving, #64 messaging and #65 notifications |
| Role workflows | #66 dashboards and #67 Tasks, catalog-backed requirements and optional Material Request linkage |

## Repeatable demonstration

Use a fresh checkout and an owned Docker stack. Follow the [Docker runbook](DOCKER_LOCAL_DEPLOYMENT.md) to trust the generated local CA in the demonstration browser. Keep the default loopback bind and leave existing development and shared databases outside this procedure.

```sh
python3 scripts/docker/stack.py prepare
python3 scripts/docker/stack.py config
python3 scripts/docker/stack.py build
python3 scripts/docker/stack.py db-up
python3 scripts/docker/stack.py migrate
python3 scripts/docker/stack.py seed-graduation
python3 scripts/docker/stack.py up
python3 scripts/docker/graduation_acceptance.py
```

Use the generated `graduationAccounts` entries in the ignored `.buildpro/docker/demo-identity.json` file. Keep the file private. The fixture provisions a Manager, Site Engineer and Procurement Officer in Graduation Builders, two independent Supplier accounts and an organization-less System Administrator. The second Supplier is a separate organization for access-denial demonstrations. Use fresh stack configuration before the first seed. For later sessions, restart the stack and reuse the same accounts and data.

The runner reports the name of a new synthetic Project. It creates an approved linked Material Request and a pending request and demonstrates an overdue assigned Task before completing it. The approved request feeds an RFQ, submitted Supplier quotation, issued Purchase Order and two confirmed shipments. Open the corresponding Project, dashboards, supplier shipment history or conversation to show the resulting records. Each rerun adds a uniquely named scenario. A failed run can leave completed steps in the database, and a subsequent run creates another scenario. Use `stack.py down` to stop the application and retain the records.

## PR #68 local verification

- The standard Compose build and startup passed on SELinux-enforcing Linux. Only the generated read-only mount files received the container label. Docker inspection confirmed the loopback entry point, private database network, and non-root, read-only API container.
- Data Protection keys survived API recreation and the synthetic data survived a PostgreSQL restart. The HTTPS boundary rejected an unsafe foreign Origin, and the native Bearer check passed login, read, logout and revoked-token rejection.
- PostgreSQL 18 clean apply and reapply, model parity, and restricted runtime grants passed on the owned Docker database. The guarded seed refused a populated target. The release diff preserves all migration and snapshot files from PR #67.
- The full Release .NET suite passed with 265 unit tests and 409 PostgreSQL integration tests, with zero skips. The integration suite exercised populated upgrades from the Projects schema on `main`, both earlier Material Request and Supplier Catalog histories, and the migration rollback guards.
- The consolidated Docker API pass used verified HTTPS, React cookies with CSRF for buyer writes, and opaque native Bearer tokens. It exercised Project membership, Task lifecycle and guards, Catalog reference protection, a linked approval, RFQ through partial shipments and receipts, messaging, notifications, four dashboards and session revocation. It also checked supplier and platform access denials.
- The React lint, 16 Node tests and production build passed with two existing lint warnings. The 32 focused Chromium tests passed. With a private trust store, Firefox loaded all four role dashboards and the Manager and Site Engineer Project Task views from the restarted Docker stack.
- Flutter analysis and 238 host tests passed. A separate host test used the real Flutter authentication, Task and dashboard clients to read Docker data over trusted HTTPS.

## F67-01 Project completion correction

The owner approved Option A after PR #67 allowed a Project with finished Tasks to complete before its issued orders were fulfilled. [PR #69](https://github.com/BuildPro-Team/BuildPro/pull/69) is the correction baseline. An active Project now requires every Task to be complete and every issued PO item to have zero ordered-minus-confirmed-accepted demand. A permanently unfulfilled order can leave a Project active indefinitely. [Project business rules and concurrency](../design/PROJECT_MANAGEMENT_CONTRACT.md#completion-eligibility).

The trusted HTTPS scenario checks the sanitized fulfillment conflict and stable Project revision before receiving, confirms the order in two shipments, checks the unfinished Task conflict, and then completes the Project after the last Task is finished. Backend regression coverage also checks partial and rejected quantities, replacement shipments, multiple items and orders, Project isolation, authorization, stale revision and both lock orders for issuance and receipt confirmation. React and Flutter test the conflict message and deliberate retry.

Local correction verification passed the Release build, 265 .NET unit tests, 110 focused PostgreSQL 18 integration tests, all 415 PostgreSQL 18 integration tests and EF model parity. The backend suites reported zero skips. React passed lint with two existing warnings, 16 Node test files, the production build and 28 Project Playwright tests. Flutter passed analysis, 70 focused Project tests and 240 host tests. The two edited Dart files pass formatting. A repository-wide check reported the same six formatting differences at the PR #69 baseline. The owned Docker stack passed the revised scenario over trusted HTTPS.

## Remaining acceptance

- Record disposition of open [Issue #32](https://github.com/BuildPro-Team/BuildPro/issues/32) and follow the [documented human review and merge procedure](../ai/DEVELOPMENT_WORKFLOW.md). [Issue #31](https://github.com/BuildPro-Team/BuildPro/issues/31) is closed as a historical governance item.
- Obtain independent technical, security and database review of the release head and resolve blocking findings. The [TM-18 decision](../design/TASK_MANAGEMENT_CONTRACT.md) retains these requirements and exact-head required CI for final acceptance and human merge.
- Complete native Android acceptance against the trusted Docker endpoint. Exercise actual Android secure storage, session restoration, logout and revoked-token rejection, and confirm that Project, procurement and Task data are visible to the appropriate roles. Host Flutter and Bearer checks provide separate evidence.
