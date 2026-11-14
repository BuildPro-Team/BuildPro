# Issue 26 — Docker local stack

Scope: [#26](https://github.com/BuildPro-Team/BuildPro/issues/26), explicit requester assignment, 2026-10-28. Baseline freshly fetched `ffe7b0b09e02ae7852cc63ee9c17a2717273b213`; isolated `feature/docker-local-stack`. Original seven edits are fingerprinted outside this worktree. PR #24 `e1025bb` stays Draft; #25 `17f0027` stays open. Neither feature worktree/PR is edited.

## Design and ownership

This task owns Compose, Dockerfiles, new Docker scripts/workflow and proportional deployment docs. No Domain/Application, DTO, schema, migration, frontend navigation or native storage changes. Existing C4 containers remain logical components of the modular monolith.

- PostgreSQL 18 on an internal network, no host port, named project-owned volume at `/var/lib/postgresql`.
- Non-root .NET 10 API, private HTTPS only; Node 24 builds existing React; Nginx serves SPA and proxies `/api/v1` over **verified TLS** to API. Original Host/Origin remain intact; forwarded metadata is discarded and never trusted. This avoids changing authentication middleware or configuring a broad proxy CIDR. Source throttling is shared at the proxy IP for this local demo.
- One loopback HTTPS entry, local per-stack CA/leaf, file secrets excluded from source/images, persistent owner-only Data Protection key volume.
- Explicit one-shot migration/inspection tool verifies exact isolated target, PostgreSQL 18, database ownership/data directory, plus orchestrator checks Docker project and volume labels/mounts before mutations. No startup migration, reset, development DB access or new schema.
- Flutter stays native; existing Bearer HTTPS client/secure storage unchanged. Emulator uses adb reverse plus trusted OS CA; physical device requires explicit LAN binding, firewall and system trust. No insecure fallback or release trust weakening.

## Steps / acceptance

1. Inspect main/worktrees/PRs, manifests, CI, auth/migrations and scoped instructions (done before edits).
2. Implement Compose/builds/secrets/TLS/bootstrap/explicit guarded migration commands. Verify static configuration and negative safety tests.
3. Implement disposable Docker CI: build, migration/parity, trusted HTTPS/browser login/CSRF/logout, mobile HTTP transport, restart persistence/keys, isolation/image inspection; no duplicate Android suite.
4. Document first setup/upgrades/recovery, Windows/Linux/device trust, diagnostic boundaries, actual evidence and PR compatibility. Disposable integration worktrees only; do not publish temporary merges or choose shared files wholesale.
5. Run available tests/self-review, compare original fingerprints, task-only commits, explicit feature push and separate Draft PR to main. Inspect exact-head CI; report local Docker/Android and combined-feature limits separately.

## Rollback / review

Revert infrastructure code/config only, stop with `down` preserving named volumes. Never remove data to recover from failed migrations; restore a separately verified backup or forward-fix after human review. Destruction requires explicit disposable confirmation and ownership proof. Human review and required CI precede any human merge. Codex never merges or enables auto-merge.

## Evidence

Initial local Docker checks BLOCKED: Docker binary/socket absent; Podman cannot access its read-only runtime directory. Installed SDK 10.0.112 does not satisfy repository 10.0.402. No database operation has been attempted. Further executed evidence will be recorded in the runbook/report and PR.

Local evidence: 10 Docker safety tests PASS; private CA/leaf validation PASS; 23 Web unit tests/lint/build PASS (one inherited warning); migration-tool and Backend Release builds PASS using existing temporary SDK 10.0.402, zero warnings/errors. No SDK pin changed. AI validation and changed-document link/secret scans PASS. Local Docker runtime remains BLOCKED.

Compatibility: Docker overlay applies without conflicts to detached PR #24/#25 heads; both npm check/build PASS, Project-schema operator build PASS. Actual merge-tree of the two feature heads has four unresolved content conflicts (SOURCE_OF_TRUTH, package.json, App, AppLayout); combined runtime NOT VERIFIED. Draft PR #27 created; GitHub Docker smoke running. Local Backend regression: 97 Unit + 2 Integration PASS, 74 PostgreSQL cases skipped with DB variables unset. Added Docker-context precedence negative regression: 11 safety tests PASS.

Runtime evidence at f84ff4c: GitHub Docker run 40753859589 PASS, including verified TLS/browser cookie/CSRF/logout, native Bearer transport, database/schema checks, API recreation/pre-restart CSRF and DB restart persistence, private network/user/image checks and ownership-scoped cleanup. PostgreSQL/model parity and AI workflows PASS; Backend/Web jobs PASS, Mobile ongoing. Local engine remains unavailable. Next commit records evidence and hardens DOCKER_CONTEXT precedence/diagnostics (11 safety tests), without domain/auth/schema changes.

Security review follow-up: split runtime DML credentials from database-owner/operator credentials; fresh-volume PostgreSQL initialization creates the restricted role and removes all server-administration powers from the bootstrap owner. Migration grants only mapped model tables and readiness verifies effective runtime restrictions (no CREATE, role administration or EF-history updates). No business schema/migration change. New source requires fresh Docker runtime CI; prior successful runtime evidence is not reused for this change.

Superseded 0aef018 Docker smoke FAIL before migration: protected data-directory inspection requires pg_read_all_settings after superuser removal. Cleanup PASS. Fix grants only that read-only operator monitoring role (never API/superuser), adds fixed-phase sanitized diagnostics and a regression proving private provider output cannot escape. 12 local safety tests PASS; corrected runtime CI is a separate gate.

Follow-up e4066a4 runtime FAIL at database-isolation before mutation, cleanup PASS. Added explicit TCP pg_isready so the image's Unix-only temporary initialization server cannot admit the migration tool early; expanded fixed diagnostic phases to distinguish connection/query and each isolation guard. No trust/permission weakening; fresh CI required.

Owned native PostgreSQL 18 diagnostic reproduction established the actual initialization failure: PostgreSQL refuses demotion of its bootstrap superuser. Corrected to three identities: bootstrap server-only, separate restricted database owner/operator, DML-only API. Fresh initialization transfers only this database to the restricted owner. No operational credential is superuser. TCP readiness remains a valid independent guard. Native test instances use fresh UID-owned private directories/sockets, no TCP, and are stopped in finally; no existing database is used.


## Step 2.1 — Mobile harness remediation (2026-10-29)

Explicit user assignment authorizes focused runner fixes on this existing branch and a separate Project-owned fixture parser correction on PR #24. Catalog PR #25 stays untouched; Draft/open states and protected checkout edits remain preserved. No business/schema/authentication changes.

The old cleanup candidate is replaced by Linux process-group supervision that retains an unreaped leader as a PID/PGID anchor, checks session/group identity before signals, observes exit without waiting for inherited stdout, applies TERM then necessary KILL, closes nonblocking pipes and records success only after cleanup. Regression tests cover inherited stdout/orphans, signals/timeouts, unrelated groups, identity mismatch, streaming and redaction. Bounded read-only adb/version/resources/port probes precede each native command; sanitized Flutter verbose output exposes DDS startup errors without credential-bearing command lines or VM-service paths. No DDS/TLS/assertion bypass.

Local checks and new exact-head CI must be recorded separately. The prior two DDS failures remain historical failures; cleanup causation is unproven until new native evidence. Docker Android-to-stack verification and unpublished combined-source testing remain separate gates. No merge/Issue closure.
