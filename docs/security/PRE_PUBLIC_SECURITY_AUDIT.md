# BuildPro pre-public security audit

Audit date: 2026-12-23. Tracking: [Issue #103](https://github.com/BuildPro-Team/BuildPro/issues/103).

**Publication verdict: `NOT READY FOR PUBLIC`.** The working branch addresses confirmed workflow, credential-handling and dependency issues. Publication still requires owner decisions on historical exposure, repository protection and licensing, plus the remaining verification gates below. Keep the repository private until the checklist is satisfied.

## Executive summary and baseline

- Repository: `BuildPro-Team/BuildPro`; private; default branch `main`; no detected license. GitHub authenticated access allowed repository administration, but organization runner administration was unavailable.
- Audited `main`: `e72613d4db056773c0677da42d21abb959d1d880` (merge of PR #98). Fetched all 71 remote branch refs and two tags, 66 advertised PR head refs and 10 PR merge refs, in separate local audit refs. The original checkout was on `ci/fedora-runner` with two unrelated Web edits. The dedicated `security/pre-public-hardening` worktree began clean at the audited `main` commit.
- The baseline GitHub API inventory returned 66 PRs (40 merged, 10 open), 656 completed workflow runs and 72 unexpired artifacts. The artifact name was uniformly `identity-test-results`.
- The audit combined redacted secret scanners, direct review of Git history and CI configuration, authenticated read-only GitHub API queries, application code review, ecosystem advisory queries, and the project verification commands. Application fixes target `main`; older branches and open PRs require independent security review before future use.
- No live credential was confirmed by the repository scans. The reported test literals and path matches were inspected in context. Historical exposure checks and publication decisions remain compulsory, including review of personal data and proprietary documentation.

## Findings and fixes

| Severity | Finding and evidence | Disposition |
| --- | --- | --- |
| Critical | npm reported [GHSA-p4f5-76q4-ffq7](https://github.com/advisories/GHSA-p4f5-76q4-ffq7) affecting the baseline Vite 8.3.4 release. A development server exposed to a network could allow remote code execution. | Updated `web/package.json` and lockfile to Vite 8.4.5, a patched compatible release. Reinstalled from the lockfile, ran lint/tests/build and repeated npm audit with zero findings. |
| High | All four workflows used mutable external Action tags for some steps. Checkout persisted repository credentials during subsequent build/test commands. | Pin every external Action to a full upstream-verified SHA, preserve version annotations in YAML comments or JSON-compatible step names, and disable checkout credential persistence in every job. |
| High | Web runtime image inventory found nine fixable high-severity entries in Alpine BusyBox, BusyBox shell and SSL client packages, alongside seven medium and three low entries. | Added `apk upgrade --no-cache` to `web/Dockerfile` within the selected stable Alpine release. See the image rescan result below. |
| Critical (scanner) | Official `postgres:18` image contains two critical scanner entries, including an unfixed distribution libxml2 advisory and a Go TLS advisory in the vendor gosu helper. The live upstream tag digest matched the scanned local image. | The affected components belong to the upstream image. Preserve project PostgreSQL 18 ownership/isolation guards and require a patched, compatible vendor image or approved reviewed mitigation and image rescan before production/public readiness. |
| High | `ci/fedora-runner` / PR #93 has ten jobs requesting self-hosted Fedora runners, despite the current default branch using GitHub-hosted runners. Registered repository runners now number zero. | Hardening branch exclusively uses GitHub-hosted runners. Owner must confirm inherited organization runner access is denied. PR #93 is already closed without merge; obtain owner approval before retiring the remote branch. |
| High | Historical Actions archives and logs become publicly visible with the repository. Identity Persistence originally uploaded raw TRX files containing arbitrary test output and identifiers; repository retention is 90 days. | Replace raw TRX uploads with a numeric-only summary from two explicit test directories. Seven-day retention, exact upload path, missing-file failure, and regression tests for sanitization. Existing data retained for owner review. |
| High | `main` protection/rulesets are unavailable on the private repository's current plan (API 403); Dependabot vulnerability alerts disabled; required SHA pinning is off. | Owner must configure enforceable protections and security features before or immediately after publication where the plan requires public visibility. No repository settings were modified. |
| Medium | API and operations runtime images each had six fixable Ubuntu `perl-base` advisory entries. | Added current stable-release package updates to the shared `backend/Dockerfile` runtime layer. See the patched runtime image verification below. |
| High (release signing) | `mobile/android/app/build.gradle.kts` assigned the debug signing configuration to release builds. Debug signing keys are inappropriate for a distributable Android release. | Configure signing using the existing ignored `android/key.properties` and a dedicated owner-managed keystore. Removed the debug fallback; releases without signing configuration are unsigned. Documented the setup in `mobile/README.md`. Verify the real release signature before distribution. |
| Medium | General API error logging passed the complete exception to ILogger, potentially exposing exception messages/inner exceptions derived from inputs or persistence errors. | `GlobalExceptionHandler` logs exception type and request ID only, keeping the sanitized 500 response. Added an integration regression injecting a controlled unexpected exception and checking both response and logs. |
| Medium | Credential-store files, production overrides, application signing material, and private developer/tool state could be accidentally staged or sent into Docker build context. | Expanded `.gitignore` and `.dockerignore` for local cloud/SSH/registry credentials, sensitive config and private artifacts. File secrets remain runtime-mounted. |
| Medium | Older workflows lacked explicit bounded timeouts for Backend, Web and Identity Persistence. | Added 30-minute Backend/Web and 45-minute Identity Persistence limits. Existing bounded job limits and test commands preserved. |
| High (publication) | Git author metadata contains two distinct non-noreply email addresses. Internal plans, AI guidance, diagrams, architecture, business requirements and archived documentation are present across the history. No detected license. | Owners must confirm consent, third-party asset rights and commercial disclosure decisions. If history contains information that must remain private, document remediation or retain a private repository. |

Severity reflects impact and exploitability in the inspected context. High publication findings are gates even where the current private repo limits immediate exposure. No confirmed cross-tenant bypass or live production secret was identified in the inspected code and scans. This is a source and verification audit, with the outstanding checks explicitly recorded.

## Secret and Git history review

Gitleaks 8.30.1, downloaded from its upstream release and checked against the published SHA-256 manifest, ran `git --redact=100 --log-opts=--all` and `dir --redact=100` against the clean fetched baseline. The expanded history included 335 reachable commits, all fetched branches, two tags and 76 PR refs (66 heads, 10 generated merges), including files deleted in those revisions.

| Scan | Result |
| --- | --- |
| Gitleaks current baseline and original tracked checkout | 1 generic API-key rule match in each scan in `compose.yaml:55`, the health-check TLS CA path/URL. False positive. |
| Gitleaks full accessible history | 5 generic API-key rule matches; all classified below. |
| Historical `docs.zip` | One distinct archive; 23 entries (14 Markdown, 3 PlantUML, 6 directories). Archive-depth scanning found zero matches. |
| TruffleHog 3.101.0 local Git scan | 1 unverified SQL Server detector hit at `scripts/account-provisioning/tests/ProvisioningAppTests.cs:248` in commit `d65618b5b8f6`. A synthetic exception-text fixture for failure sanitization. External credential verification was disabled to avoid sending candidate secret material to services. |
| Final tracked working-tree scan | Final code and documentation snapshot (786 tracked/new files) returned one known false positive at `compose.yaml:55` from Gitleaks. Independent TruffleHog filesystem scan returned zero findings. The redacted full-history baseline scan results above remain unchanged. |
| GitHub metadata | Gitleaks scanned 102 issue/PR records, 206 issue comments, 66 PR records, 2 inline review comments and 30 reviews from all 66 PRs. Zero rule matches and no recognized GitHub user-attachment URLs or email-like strings in the scanned text. |

Historical Gitleaks hits, with values omitted:

- `d65618b5b8f6` — `scripts/account-provisioning/tests/TestSupport.cs:68`, `tests/Integration/ProvisioningPostgresTests.cs:21`, and `tests/ProvisioningAppTests.cs:39` under the same script directory. Fixed test-only password fixtures and a test of credential argument rejection. These are on a historical provisioner branch; they must never be used as real account credentials.
- `a689b15fed00` and `f84ff4c8ac1d` — `compose.yaml:55` and `compose.yaml:50`, respectively. Both are HTTPS health-check CA file/endpoint syntax with no credential value.

No key, keystore, database dump, or TRX path was found among historical tracked sensitive file extensions. Source scans do not establish absence of all secrets in binary screenshots or unreachable server-side objects. No destructive history action or credential verification against a real service was performed. If a later review identifies an actual credential, revoke or rotate it immediately, remove active references, identify exposed refs/artifacts, prepare an owner-approved history or Actions-data remediation plan, and repeat scans. Publication remains blocked until the credential and exposure are resolved.

## Self-hosted runners and workflows

Repository-level GET `/actions/runners` returned 0. Organization runners and groups returned a missing `admin:org` scope. Runner group access, organizational registration policies, and public-repository eligibility require independent admin verification. No changes to organizational or repository runner settings were made.

Across 335 reachable commits, inspected 34 distinct historical workflow blobs. The runner declarations comprised 85 `ubuntu-latest`, two `ubuntu-24.04`, and ten `[self-hosted, linux, fedora]` occurrences across unique revisions. Exactly one reachable commit used the Fedora runner labels, `251b53761f793b683ebb200e9910f3b92d9f1e20`; the remote Fedora branch and closed, unmerged PR #93 retain that commit. No additional custom runner label was found. GitHub reported four runs on the Fedora branch, 11 jobs labeled self-hosted and one job actually assigned to a runner. The direct job-log endpoint for the historically assigned runner was unavailable, although its run archive was inspected. Owners must verify historical runner host and infrastructure identifiers before publication. The Fedora branch is a runner-only divergence, with 10 changed job `runs-on` definitions relative to its base; it has no reason to be used for future CI without conversion. Keep it retired and obtain owner approval for remote branch cleanup. Current `main` and the hardening branch use `ubuntu-latest` everywhere.

| Workflow | Trigger and security improvements |
| --- | --- |
| `ci.yml` | Ordinary PR and selected push triggers, read-only contents, checkout credentials disabled, all actions pinned, timeout limits. Backend, Web, real HTTPS, Flutter and Android checks retained. |
| `ai-setup.yml` | Every PR and main push. Read-only, five-minute bound, pinned checkout/Node and no persisted credentials. Its JSON-compatible validator now enforces these controls and has a regression test. |
| `docker-local-stack.yml` | Ordinary path-filtered PR/main push, read-only, bounded, SHA pins and checkout hardening. Disposable local stack and native Android tests retained. |
| `identity-persistence.yml` | Path-filtered PR/main push, read-only, bounded. Strong disposable PostgreSQL 18 bootstrap, masking of generated connection configuration, model parity and existing tests retained. Artifact sanitization tests and numeric aggregate upload with seven-day retention. |

The tag-to-commit resolution was confirmed using each upstream repository's GitHub commits API. The existing Android emulator runner commit was also verified. The inspected direct shell expression with dynamic text uses a matrix suite value from a fixed workflow list; fixture IDs and cleanup IDs enter through environment variables, and cleanup verifies the ID. No `pull_request_target`, privileged `workflow_run`, repository secret expression, or Actions artifact download exists in these baseline workflows. Token permissions are `contents: read`; no workflow requires repository writes. npm caching is keyed by the committed lockfile and GitHub's cache scopes isolate fork PR caches from default-branch writes. Flutter caches and transitive action dependencies remain subject to upstream compromise and must be reviewed on updates. Require full SHA pins at the repository/organization policy level when available. [GitHub Actions secure-use guidance](https://docs.github.com/en/actions/reference/security/secure-use)

## Historical Actions logs and artifacts

GitHub API at baseline returned 656 runs, 72 unexpired artifacts, and 90-day retention. All artifacts were named `identity-test-results`. Historical ZIP contents were downloaded into private temporary directories, inspected without displaying payloads, then removed after scanning. The scan used archive-depth Gitleaks, format/entry counts, credential and non-test-email patterns, and a separate context classification of candidate matches. Pattern matches are triage evidence, since test names, code snippets, masked expressions and vendor addresses can resemble credentials.

All advertised archives were eventually downloaded and scanned after retrying transient errors. No Gitleaks rule matches were found in any archive.

| Archive scope | Coverage | Entries | Credential-like pattern archives | Non-test-email-like pattern archives |
| --- | ---: | ---: | ---: | ---: |
| Identity artifacts | 72/72 | 144 | 12 | 12 |
| Latest attempt per workflow run | 656/656 | 1812 | 192 | 120 |
| Earlier rerun attempts | 18/18 | 162 | 14 | 15 |

In the 12 artifact archives with broad regex hits, the additional context scan located them in the TRX `UnitTestResult:testName` and `UnitTest:name` fields, including test-like email strings. This supports the decision to upload counters only.
Additional context classification covered 204 latest-run candidate archives; it left 368 credential-like and 4 email-like occurrences unresolved by the heuristic. These are candidates for restricted owner review; no live credential was confirmed.
Additional context classification covered 15 prior-attempt candidate archives; it left 50 credential-like and 1 email-like occurrences unresolved by the heuristic. These are candidates for restricted owner review; no live credential was confirmed.
The automated analysis covers text patterns and archive structure. Full manual confidentiality review, sensitive infrastructure descriptions, attachments outside the GitHub metadata patterns and ambiguous personal data still require the owners’ restricted review.

The historical retention period must be reviewed by the owners. Existing runs/artifacts have been preserved. Before publication, resolve every unresolved candidate and personally approve release of the historical output, or explicitly authorize removal of sensitive runs/artifacts. GitHub makes prior Actions history and logs viewable when visibility changes. [GitHub visibility guidance](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/managing-repository-settings/setting-repository-visibility)

## Application and infrastructure security review

| Area | Inspected behavior and security boundary |
| --- | --- |
| Authentication | `Program.cs`, `AuthenticationBoundaryMiddleware`, `OpaqueSessionHandler`, `SessionCsrfMiddleware`, `PostgresAuthenticationStore`, `LoginAttemptLimiter`, `PasswordHashingService`: fallback authenticated-user policy, active user/organization checks, opaque digest-backed sessions, secure HttpOnly SameSite cookies, CSRF/origin checks, TLS required for credential transport, login body/attempt/concurrency limits, framework IdentityV3 hashing with explicit 220,000 minimum iterations. Rate limits are in-process and deployment must account for proxy/multiple-instance limits. |
| Tenant and resource authorization | Reviewed controller policies and actor extraction, Project/Material Request/Supplier and procurement stores, RFQ active organization/role and membership filters, limited supplier invitations/own quotes/orders, delivery receipt role checks, conversation participation and scoped recipient/notification/dashboard queries. Store queries filter IDs within the actor resource scope and return concealed missing resources where appropriate. The existing negative tests exercise dual-role, cross-tenant, inactive identity and supplier denials. |
| Inputs, SQL and errors | Explicit DTOs, duplicate JSON property rejection, bounded login payload, parameterized EF LINQ and interpolated SQL. Raw SQL examples use fixed statement text. Sanitized ProblemDetails and development-only OpenAPI/database health. Complete exception-object logging was corrected in this branch. No runtime file upload controller or multipart API was found on baseline `main`; future image/upload work requires size/type/content validation and private storage authorization. |
| Web | Auth-owned same-origin cookie/CSRF transport; browser persistent storage only for logout intent and language preference in inspected authentication/i18n files. No unsafe raw HTML rendering sink was found in `web/src`. The sole referenced Vite variable is public API base configuration. Nginx CSP restricts scripts/origins and frame embedding, with inline styles permitted. Vite advisory remediated. |
| Flutter | `DeviceCredentialStore` uses Android secure storage, namespace and API-origin-bound keys; authentication rejects HTTP; no custom trust bypass was found in production `mobile/lib`. Default emulator base URL is local development configuration, with secure login required. Main Android manifest has Internet permission and backup disabled; cleartext permission is in the debug manifest only. Removed the debug-key fallback for release signing, using private Gradle configuration instead. Release trust must remain platform-validated. Real native execution remains an acceptance check. |
| Configuration and containers | `appsettings*.json` baseline has no `ConnectionStrings` section or Authentication secrets. Runtime DB credentials live in controlled local secret files; Docker stack creates isolated synthetic accounts with generated credentials. API image is non-root, read-only with dropped capabilities, data protection volume, and no direct host port. PostgreSQL is internal-only and uses separate bootstrap, owner and runtime roles. Entrypoint is loopback by default with verified TLS upstream and exact Host allowlist. Nginx already suppresses request contexts and access logs to avoid query credential disclosure. Production deployment hardening still needs real infrastructure verification, external secrets, API and data-protection-key lifecycle, encrypted key storage at rest, trusted TLS and no direct API host exposure. |

Changes affect CI and artifact handling, configuration exclusions, Web runtime packages and Vite, and sanitized error logging. No schema migration or domain contract change was needed. This review is scoped to code at the audited default branch and does not substitute for adversarial runtime testing of every endpoint or review of future unmerged branches.

## Dependency vulnerability evidence

| Ecosystem | Result |
| --- | --- |
| .NET | `dotnet list backend/BuildPro.slnx package --vulnerable --include-transitive --format json` returned 0 and reported six projects, zero vulnerable package entries. |
| npm | Initial audit returned 1 critical finding for Vite (GHSA above). Updated to 8.4.5; `npm audit --json` returned 0 with zero vulnerabilities at all severity levels. |
| Flutter/Dart | Queried OSV's Pub ecosystem using all 63 non-SDK package/version entries in the committed `pubspec.lock`; 63 responses, no known vulnerability entries. `dart pub outdated --json` ran, but is an outdated-version report. Flutter dependency resolution and tests require a compatible SDK. |
| Container images | Trivy 0.77.0 scanned the current official `postgres:18` image (local digest matched upstream). It reported 2 critical, 114 high, 191 medium, 155 low and 26 unknown package entries. The listed fixes (1 critical, 29 high, 32 medium, 4 low) were all for its embedded Go binary, not installable distribution package updates. Critical matches are libxml2 [CVE-2026-6653](https://security-tracker.debian.org/tracker/CVE-2026-6653) (unfixed in the scanned distro) and Go stdlib [CVE-2025-68121](https://pkg.go.dev/vuln/GO-2026-4337) in the upstream `gosu` helper. Trivy also flagged the vendor image snakeoil private-key path. BuildPro generates separate TLS material, and the scanned stack keeps PostgreSQL internal-only. The vendor image findings require upstream refresh or independently reviewed compatible remediation and rescan; package presence does not prove the relevant code path is reachable. The original Web image reported 9 high, 7 medium and 3 low fixable entries. After the Alpine update it built successfully and rescanned with zero vulnerability or secret matches. The original API/tools images each reported 51 medium and 5 low, including six fixable perl-base entries. After the Ubuntu package update both rebuilt and rescanned at 45 medium and 5 low each, with no available fixes listed and zero secret matches. No critical/high entries remain in the patched application runtime images. A network-isolated Web container check passed. The final patched-image disposable stack passed configuration, migration/reapplication, synthetic seeding, HTTPS health, native bearer transport, restart persistence, network/image isolation, negative cases and cleanup. |

Vulnerability databases cover known advisories at audit time. They do not prove absence of undisclosed vulnerabilities or runtime misconfiguration.

## Repository policies

| Control | Observed | Required owner action |
| --- | --- | --- |
| `main` protection and rulesets | API returned HTTP 403, requiring paid plan or public visibility. | Require PRs, at least one independent approval, stale approval dismissal, required CI, resolved conversations, no force push/deletion, restricted bypass/direct push, and workflow/CODEOWNERS review as appropriate. Establish applicable rules before transition if possible and immediately after publication for public-only capabilities. |
| Actions | Enabled; all Actions allowed; SHA pinning not required; default token read-only and cannot approve PRs. | Keep read-only, require full SHA pinning, restrict trusted Actions as practical, protect workflow edits. |
| Private fork PRs | Running fork PR workflows disabled; no secrets or write tokens sent. Public approval policy endpoint unavailable for private repo. | Require approvals for outside contributors, retain read-only PR tokens without secrets, check settings again immediately after visibility change. |
| Secret scanning/push protection | Secret scanning alerts endpoint returned HTTP 404 (disabled). Public-only push protection availability was not established. Repository Actions secret and variable counts were both zero; organization-level policies required `admin:org`. | Enable available GitHub secret scanning and push protection; review alerts before publication and after visibility transition. |
| Dependabot/dependency graph | Vulnerability alerts disabled (API HTTP 404). Dependency-graph SBOM endpoint returned 404. Code-scanning endpoint returned 403 requiring Advanced Security. | Enable dependency graph, Dependabot alerts and security updates where available. Configure review of supported ecosystem updates, including Actions pins. |

Check the required status names on the eventual PR run. The path-filtered Identity and Docker checks can be intentionally skipped for unrelated paths. Branch-protection design must ensure required checks report on every applicable PR (use a stable required aggregate or unfiltered checks before making filtered jobs universally required). [GitHub Actions secure-use reference](https://docs.github.com/en/actions/reference/security/secure-use)

## Public exposure and licensing

Repository history includes internal AI instructions (`AGENTS.md`, `.agents/skills`, `docs/ai`), architecture and deployment guides, business/domain requirements and historical `docs.zip`. The current repository contains no detected `LICENSE` or `COPYING` file. Git metadata has three distinct author email addresses, two of which are non-noreply addresses. Image assets and older branch content still require owner rights and confidentiality review. No confirmed real customer/supplier credential or account data was found in the scanned text. The scope included issue/PR metadata and comments. The API reported zero releases or release assets, disabled wiki, Pages and Discussions, and no community security policy file. Historical image metadata inspection covered 15 distinct image blobs with zero EXIF or text-metadata candidates. Image content and external/private links still require the owner’s visual and rights review.

| Option | Implication |
| --- | --- |
| Proprietary license | Preserve commercial control; publishing exposes implementation and GitHub users can view/fork under its service terms. Retain private commercial source if confidentiality matters. |
| Source-available license | Chosen terms can permit limited viewing/use or impose commercial restrictions. Obtain legal review for enforceability and compatibility with upstream assets/dependencies. |
| Open-source license | Grants reuse/modification/redistribution rights under the selected license; can support commercial services but requires owners to accept those rights and comply with third-party licensing. |
| Private commercial repository | Minimizes irrevocable source/history exposure while ownership and business model are unresolved. It allows later deliberate publication of reviewed material. |

Recommendation: keep BuildPro private while owners determine contributor copyright, university obligations, third-party assets/dependencies and the commercial model. If public source is deliberately selected, agree a license with all rightsholders and review the GitHub visibility/fork consequences first. No license was added. [GitHub repository licensing](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/licensing-a-repository) · [GitHub terms](https://docs.github.com/en/site-policy/github-terms/github-terms-of-service) · [Open Source Definition](https://opensource.org/osd)

## Verification

| Check | Actual result |
| --- | --- |
| .NET SDK/build | SDK 10.0.404 satisfies `global.json`; restore and Release build succeeded (2 warnings, 0 errors). Initial non-database tests: 316 unit passed and 71 integration passed, 226 PostgreSQL skips. |
| PostgreSQL 18 | Used a new loopback-only container and the existing CI ownership/proof bootstrap with random SCRAM credentials. Tool restore and model parity passed. Full test run passed 316 unit + 446 integration tests, zero skips/failures. Owned container cleanup passed; no existing DB was selected. Actual two-TRX sanitized summary reported 762 executed/passed, zero other counters. |
| Web | `npm ci`, `npm run check` (lint, 123 tests passed, build), and post-fix `npm audit` succeeded. The Playwright command reported 228 infrastructure failures due to its absent Chromium executable; the bounded browser install retry encountered connection resets, timed out (exit 124), and the browser assertions remain unverified. |
| Flutter | Initial SDK 3.44.8/Dart 3.12.2 could not satisfy the project. Recovered the pinned 3.47.7/Dart 3.13.5 SDK in a private ignored location after tool download/disk-space failures. `flutter pub get`, `flutter analyze` (no issues) and `flutter test` (255 passed) all succeeded. |
| Android | Attempted `flutter build apk --debug --no-pub` using an isolated copy of the installed SDK; exited 1 reporting no usable Android SDK. The installation lacked ADB, emulator, command-line SDK manager and NDK; the Gradle signing report and native Android HTTPS/Keystore execution could not be performed. Release signing configuration is statically reviewed and requires native build/signature verification. |
| Docker | Temporary Compose v2.40.3 enabled config validation. The first build exited 1 with safety-wrapper diagnostics suppressed. Direct bounded retry built successfully, provisioned an owned disposable stack, migrated and reapplied, seeded, passed HTTPS health, native bearer transport, data/key persistence, isolation/image/negative tests and cleanup. All three patched image builds and scans separately passed. Repeated the complete owned-stack smoke with the three patched application runtime images. All final steps (configuration, migration/reapplication, synthetic seeding, health, native bearer transport, persistence, image isolation/negative cases, cleanup) exited 0. |
| AI, workflow and safety | AI configuration validator and Node validator test file passed; Python Docker safety tests (65), real HTTPS fixture safety tests (50), artifact sanitizer regressions (2), Actionlint 1.7.12 on all four workflows and `git diff --check` passed. |
| External GitHub-hosted CI | Verification will be requested on the dedicated draft PR; human review and exact-head CI are required before merge. |

## Remaining blockers and readiness decision

- Owners must resolve full historical Actions confidentiality/PII review, review public-source and licensing rights, and confirm organizational runner inheritance/policies. Obtain explicit owner authorization before any history rewrite, branch deletion, or deletion of historical runs/artifacts.
- Establish `main` protection, review policy and security features under the available plan. Verify controls immediately after any future transition.
- Complete the outstanding native Android HTTPS/Keystore, browser and container verification listed above. The isolated PostgreSQL persistence/model parity, Flutter analysis and widget tests passed.
- Complete independent security review of open feature PRs before they merge, especially public registration, account provisioning and record-image work. Merely making the repo public does not authorize changes to deployed production services.
- Obtain exact-head green GitHub-hosted CI, human security review, and repeat final scans after all fixes and owner-required remediation. Repository visibility changes and merges are owner-controlled release steps.

**Final verdict: `NOT READY FOR PUBLIC`.** See [publication checklist](PUBLIC_RELEASE_CHECKLIST.md).
