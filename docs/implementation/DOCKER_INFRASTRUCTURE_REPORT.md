# BuildPro — Docker Infrastructure Implementation Report

Issue [#26](https://github.com/BuildPro-Team/BuildPro/issues/26) adds optional local/demo infrastructure around the existing modular monolith. Configuration presence alone is not deployment completion. Labels below are **PASS / FAIL / BLOCKED / NOT VERIFIED**, scoped to the evidence described.

## A. Repository safety and branch state

**PASS:** freshly fetched remote main `ffe7b0b09e02ae7852cc63ee9c17a2717273b213`; separate `feature/docker-local-stack` at `artifacts/worktrees/docker-local-stack`. Seven original modifications fingerprinted before work; existing feature worktrees are untouched. No PR merge, auto-merge, direct main push, feature PR edit or existing database mutation is authorized/performed.

## B. Existing deployment architecture assessment

**PASS:** inspected C4/deployment/authentication/security documents, source authority, README, Program/middleware/settings, Vite/auth/health adapters, native configuration, migration factory/guard/history, PowerShell scripts and all three existing workflows. C4 containers are logical runtime components. Docker was absent from verified main. Historical HTTP scaffolding cannot support the accepted authentication boundary; the added runbook supplies trusted HTTPS without altering authentication code.

## C. Docker Compose topology and files added

**PASS (source implementation):** `compose.yaml`, `.dockerignore`, backend/Web multi-stage Dockerfiles, Nginx configuration/templates, non-secret `docker/.env.example`, `scripts/docker/stack.py`, one-shot `scripts/docker-tools`, dedicated Docker CI, real browser smoke and operation safety tests. A two-line health URL fix preserves the `/` same-origin public base; no React navigation/auth redesign. README and architecture documents link the runbook. [Plan](../ai/plans/26-docker-local-stack.md).

## D. Images, networks, ports and volumes

**PASS (configuration):** PostgreSQL 18; .NET 10 SDK→ASP.NET runtime; Node 24→Nginx stable Alpine. API/tools UID 1654, read-only root, capabilities dropped. PostgreSQL `database` and API `proxy` networks are internal; web alone additionally joins `entry`. Only loopback 8443 is published. PostgreSQL 18 volume uses `/var/lib/postgresql`, Data Protection keys use owner-only `/var/lib/buildpro/keys`. Upstream patch tags are mutable; immutable digest pinning/offline image distribution is a remaining release-hardening item.

## E. HTTPS, cookies, CSRF and mobile Bearer security

**PASS (design/source):** TLS terminates at Nginx and is re-established with certificate verification to API identity `api`. Original Host including external port and Origin survive; incoming forwarding metadata is removed and never trusted. Existing authentication/CSRF middleware is unchanged; no public HTTP/API/DB bypass, cookie rewriting or credential redirect. Proxy access/request-context logs are disabled. Private CA key never mounts. Shared proxy-IP login throttling is an explicitly documented demo limitation. Real Docker runtime results are recorded below, separately from source review.

## F. Environment variables and secrets

**PASS (local preparation):** per-stack random database/account credentials, unique ownership record, private TLS CA/leaf generated successfully. Private parent directory mode 0700; CA key 0600; files needed by non-root containers 0644 behind the protected parent; Windows preparation applies an owner ACL. Compose local file secrets are bind mounts, not an encrypted secret vault. Generated files are ignored and excluded from build context. The final source separates owner/operator and DML-only API credentials; initialization separates the PostgreSQL-required bootstrap superuser from the non-superuser migration owner and DML-only API; readiness checks effective runtime privileges, including denial of schema creation and EF-history updates. No backend secret is in VITE; VITE contains only public `/`.

## G. EF migrations and PostgreSQL persistence

**PASS (source compatibility):** no migration/model/snapshot change. Tool references the existing Infrastructure and preserves all four baseline migrations: `20261024110809_InitialIdentityOrganization`, `20261024181141_AuthenticationSessions`, `20261025190103_AddMaterialCatalog`, `20261026150639_AddMaterialCatalogConcurrency`. Both Docker volume/network/service ownership and PostgreSQL exact target/owner/version/data-directory checks precede mutations; prefix alone is insufficient. Startup never migrates/seeds. **PASS locally:** Backend regression run with database targets explicitly removed: 97 Unit + 2 non-database Integration pass, 74 database-dependent cases skipped. **BLOCKED locally:** actual database/migration/persistence checks require a usable Docker engine. Current schema proof is not inferred from general health.

## H. Local startup and shutdown commands

**PASS (documented workflow):** `prepare → config → build → db-up → migrate → [seed-demo] → up → health`; trust generated public CA before browser login. Stop with `python3 scripts/docker/stack.py down`, preserving volumes/keys. Upgrade, renewal, diagnostics and explicit guarded disposable destruction are documented in the [runbook](DOCKER_LOCAL_DEPLOYMENT.md). Never routinely use `down -v` or volume prune.

## I. Actual Docker verification results

- **PASS:** local private TLS preparation, actual CA/leaf verification and 12 safety tests; YAML structural parsing and script syntax checks.
- **BLOCKED locally:** `docker compose config --quiet`, image builds, Compose startup/health, runtime permissions/network/image inspection and restart experiments. Docker binary/socket absent. Podman is installed but its runtime directory is read-only under this execution profile; it is not reported as Docker evidence.
- **PASS (executed GitHub-hosted runtime at `f84ff4c`):** [Docker Local Stack run 40753859589](https://github.com/BuildPro-Team/BuildPro/actions/runs/40753859589), Docker HTTPS smoke job 123047394062, completed successfully. Logs confirm real `docker compose config --quiet`, all image builds/service startup, controlled migrations twice, synthetic provisioning, database readiness/model parity, actual React trusted-HTTPS/deep-link/login/CSRF/cookie/logout/replay, foreign-Origin rejection, forged-forwarding rejection, API recreation with pre-restart antiforgery token/current cookie, DB restart with retained identity, network/port/user/permission/image inspection, and owned-volume cleanup. No local Docker execution is claimed. These results predate the final least-privilege role change; that source head requires its own CI conclusion in the PR handoff.

**FAIL (superseded role-hardening revision `0aef018`):** [run 40755216055](https://github.com/BuildPro-Team/BuildPro/actions/runs/40755216055) stopped before migrations at the database-isolation boundary after owner restriction; raw provider diagnostics were suppressed. Cleanup PASS. The follow-up grants the operator only the predefined read-only settings role and adds fixed-phase sanitized failure reporting; it does not restore superuser privileges or broaden API permissions. The subsequent `e4066a4` run also stopped at database isolation. An owned fresh native PostgreSQL 18 reproduction established the actual init error: the bootstrap superuser must retain SUPERUSER. The final design therefore keeps bootstrap server-only, creates a separate non-superuser database owner and transfers ownership; no API/operator credential has superuser powers. The monitoring grant remains necessary for restricted-owner directory inspection. Review identified that Unix-socket pg_isready can accept the official image’s temporary initialization server before role setup/final TCP startup. The corrected health check requires TCP readiness, and fixed phases now distinguish connection, query, owner, directory, version and role power checks. These corrections require fresh runtime CI; neither failed revision is counted as a pass.

## J. React and Flutter real integration evidence

**PASS locally:** npm offline restore, lint (one inherited health-hook warning), 23 individual Node tests and production build. Migration-tool and complete Backend Release builds pass with SDK 10.0.402, zero warnings/errors; the pre-existing temporary SDK was reused without changing repository pins. New root-base URL regression included. **BLOCKED locally; PASS on GitHub at `f84ff4c`:** real Docker React HTTPS/browser/CSRF/logout and native Bearer transport execution (linked Docker run above). The new smoke executes these against real Compose services with TLS verification and private browser CA trust, including pre-restart CSRF token/current-cookie survival. **NOT VERIFIED:** actual Flutter Android emulator/device against Docker and OS-backed storage; HTTP Bearer smoke is not device evidence. Native client/release trust configuration remains unchanged.

## K. Compatibility with PR #24 and PR #25

**PASS (remote inspection):** #24 open Draft at `e1025bb458737c81b8f7fc469e7b3fb951dde9a5`; #25 open at `17f00273067866a409f918e6ff18eb20f345f2b5`. Docker adds no change to their Program, DbContext/migrations, auth adapters, App/Layout, package scripts or existing CI. Both Dockerfiles consume current feature source rather than a copied scaffold. Future reviewed Project migration is compiled into the one-shot tool automatically.

**PASS (executed separate overlays):** Docker commit applies cleanly with `cherry-pick --no-commit` in detached worktrees at both actual heads. Each overlay passes offline npm restore, lint/tests/production build (4 Project test files, 8 Catalog test files; one inherited warning each). The operator compiles against the actual Project schema with zero warnings/errors. No temporary commit/merge was published.

**BLOCKED (actual combined merge-tree):** `git merge-tree --write-tree origin/pr-24 origin/pr-25` reports four content conflicts: `docs/ai/SOURCE_OF_TRUTH.md`, `web/package.json`, `web/src/app/App.jsx`, `web/src/layouts/AppLayout.jsx`; shared CI auto-merges but still needs semantic review. No shared-file conflict was resolved or branch changed. **NOT VERIFIED:** combined runtime. They overlap in `ci.yml`, `SOURCE_OF_TRUTH.md`, `package.json`, `App.jsx`, `AppLayout.jsx`. Integration must preserve Project path/history/auth generations and Material Catalog navigation/role rules, union relevant scripts/jobs, and retain both evidence updates. Do not pick either shared file wholesale. Any temporary integration experiments stay detached/unpublished; exact executed results are added to the PR handoff.

## L. Git commits, Draft PR and current-head CI

**PASS (publication):** task-only Conventional Commit `f84ff4c8ac1d71e3011a45515cbd03cd8df28d1d`, explicit `HEAD:refs/heads/feature/docker-local-stack` push and separate [Draft PR #27](https://github.com/BuildPro-Team/BuildPro/pull/27) targeting main, linked to #26. At infrastructure revision `f84ff4c`, [Docker smoke](https://github.com/BuildPro-Team/BuildPro/actions/runs/40753859589), [PostgreSQL/model parity](https://github.com/BuildPro-Team/BuildPro/actions/runs/40753859464) and [AI setup](https://github.com/BuildPro-Team/BuildPro/actions/runs/40753859414) PASS. General [BuildPro CI](https://github.com/BuildPro-Team/BuildPro/actions/runs/40753859916) has successful Backend/Web jobs; Mobile is still running at this evidence capture. Final PR URL/SHA and latest-head workflow conclusions belong in the published handoff; this report does not reuse CI evidence from PR #24/#25 or earlier source. No image publishing/public deployment/merge is part of this task.

## M. Remaining risks and limitations

Local Docker and Android execution unavailable; real Docker runtime execution succeeded on the isolated GitHub runner; trust provisioning must be verified on each actual client; leaf/CA expiration requires deliberate renewal; proxy source throttling is aggregated; local file secrets/Data Protection keys/volumes are not encrypted at rest; production credential separation, backup/restore drills, monitoring and public hardening are not qualified. Current image tags track patches rather than immutable digests. Combined feature/navigation integration and independent human review remain gates. **NOT VERIFIED** means no claimed evidence; it is not a silent pass.

## N. Five graduation-defense questions and answers

1. **Why use Docker here?** It packages the existing API, React static host and PostgreSQL into a repeatable local/demo environment; it does not split the modular monolith or replace native Flutter.
2. **How do cookies and CSRF survive the proxy?** Both hops verify HTTPS, original Host/Origin stay exact, Web uses the existing Secure HttpOnly host-only cookie and fresh antiforgery token; no client-supplied forwarding metadata is trusted.
3. **Does a healthy API prove the database works?** No. API health is liveness; the guarded operator check separately verifies actual PostgreSQL connectivity, ownership/version, model parity and applied migration state.
4. **What survives a container replacement?** PostgreSQL rows and Data Protection keys live in distinct named volumes; stopping with `down` retains them. Only separately confirmed disposable destruction removes owned volumes.
5. **How does Flutter share the backend safely?** It targets the same HTTPS origin using the existing opaque Bearer contract and OS-backed storage. Device routing and actual native certificate trust must be verified; cookies/CSRF are not substituted for the native flow.

## O. Recommended integration and merge order

Human maintainers review #24 and #25 independently; neither is modified by this work. Docker can be reviewed independently against current main. Integrate one feature at a time, reconciling shared navigation/CI semantically, then add/rebase-forward infrastructure by the team's non-destructive history policy and rerun Compose against the resulting merged schema/client source. Require the Docker HTTPS smoke, existing API/PostgreSQL/Web/Mobile checks and actual Android endpoint validation before a combined graduation demonstration. Humans alone choose/perform merges; no automatic merge order or public deployment is executed.
