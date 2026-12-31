# BuildPro public release checklist

**Status: `NOT READY FOR PUBLIC`**. Refer to the [pre-public security audit](PRE_PUBLIC_SECURITY_AUDIT.md) and [Issue #103](https://github.com/BuildPro-Team/BuildPro/issues/103). All checked items refer to evidence at the audited revision and the hardening branch; repeat after new changes.

**Current visibility status (2026-12-31):** The repository is public for owner-authorized controlled testing only. This is not public-release, production, or pilot approval. The audit's 2026-12-23 private-repository baseline is historical; the current release verdict remains `NOT READY FOR PUBLIC`. All unchecked mandatory requirements below remain outstanding, and Issue #103 stays open.

## 1. Completed requirements

- [x] Refreshed `main`, fetched remote branches, tags and advertised PR head/merge refs, recorded the baseline, and used an isolated worktree.
- [x] Verified repository visibility and default branch, inventoried runner policy, PRs, workflow runs and artifacts.
- [x] Confirmed zero repository-level self-hosted runners and inventoried Fedora workflow references.
- [x] Ran Gitleaks current-source/history and historical archive scans, and a second local TruffleHog Git scan. Classified detected fixture/path matches without including values.
- [x] Pin external Actions to upstream-verified full SHAs, disable checkout credential persistence, retain read-only workflow token and add missing job time bounds.
- [x] Limit future identity artifacts to allowlisted numeric test summaries and short retention with sanitization regression coverage.
- [x] Harden credential/developer file exclusions and sanitize unexpected exception logs.
- [x] Remove automatic Android debug signing from release builds and document private release signing configuration.
- [x] Run .NET, npm and committed Flutter lockfile advisory checks; remediate the critical Vite finding and verify npm audit returns zero.
- [x] Inspect current API auth/session/resource-scope code, React transport/storage, Flutter credential storage and local Docker security defaults.
- [x] Inspect repository policies and prepare licensing options and release gates.
- [x] Push focused audit/hardening commits and open [draft PR #104](https://github.com/BuildPro-Team/BuildPro/pull/104) targeting `main`. Attempt GitHub-hosted CI and record the billing gate.

- [x] Scan 72 historical artifacts, all 656 latest workflow attempts and 18 earlier rerun attempts; retry failed downloads and preserve existing data.
- [x] Complete isolated PostgreSQL 18 provisioning, model parity, and 762 backend tests with zero skips.
- [x] Rebuild and scan the Web, API and operations runtime images, remove all listed fixable entries in those application images, and pass the final patched-image Docker stack smoke and cleanup.
- [x] Pass Web lint/unit test/build, Flutter analysis and 255 widget tests, the AI validator, workflow syntax and artifact sanitization regressions.

## 2. Mandatory requirements before publication

- [ ] Resolve all remaining historical logs/artifacts and public metadata confidentiality candidates. Confirm disclosure of historical personal data, documentation, images, business plans, and third-party material with owners and contributors.
- [ ] Organization administrator confirms no inherited self-hosted runners or runner groups permit this repository or public-repository execution. Confirm obsolete Fedora branch/PR cannot be used for CI.
- [ ] Ensure no active or historical credentials remain exposed. Rotate/revoke any subsequently confirmed secret, remove active usage, and rescan after approved remediation.
- [ ] Complete outstanding application/mobile and container image verifications recorded in the audit (including upstream critical image advisory resolution). Verify Android release artifact signing with a dedicated owner-managed keystore before distribution. Have the owner resolve the GitHub Actions account-payment or spending-limit gate, then require all expected checks on the final head; resolve critical/high confirmed vulnerabilities.
- [ ] Perform human security review of this PR and any open feature PRs intended for release. Resolve all critical/high findings and validate tenant/Supplier isolation. Never merge directly to the default branch.
- [ ] Establish branch protection or a ruleset under the current plan where possible, including a stable required CI check design for path-filtered jobs.
- [ ] Decide commercial/public disclosure and licensing rights with the repository owners. Preserve the private repository until the decision is documented.
- [ ] Record an accountable owner sign-off on the complete checklist and approved plan for any public-only settings.

## 3. Actions requiring owner approval

- [ ] Decide whether to delete the obsolete remote `ci/fedora-runner` branch after confirming no required work remains. Its related PR #93 is already closed without merge.
- [ ] Decide whether any historical runs/artifacts containing sensitive material must be removed. Approve the exact affected records and retention decision before deletion.
- [ ] Approve exact history remediation if private material cannot be published (including possible changes to refs/forks and hosted data). Do not rewrite history by default.
- [ ] Approve repository security settings, organization runner restrictions, branch protection and any plan changes.
- [ ] Approve the license and contributor/IP strategy. Obtain agreement on disclosure of historical author information and third-party materials.
- [ ] Human maintainers review and merge the hardening PR, then explicitly authorize the repository visibility transition only after all gates are satisfied.

## 4. Settings to activate immediately after publication

Use before publication where the existing private plan supports the control.

- [ ] Require pull requests to `main`, at least one independent approval, stale approval dismissal, conversation resolution, required successful CI, and restricted direct pushes and admin bypass. Block forced updates and branch deletions. Authorize CODEOWNERS for critical workflow/security paths if appropriate.
- [ ] Require full SHA pins for external Actions, restrict allowed Actions where practical, set default token read-only and disallow workflow PR approval. Require outside-contributor workflow approval and prevent sending secrets or write-capable tokens to fork builds.
- [ ] Activate secret scanning, push protection, dependency graph, Dependabot vulnerability alerts and security updates. Triage resulting alerts and review code-scanning features available to public repositories.
- [ ] Apply approved retention for future logs/artifacts and enable a private vulnerability-reporting mechanism with maintainers' approval.

## 5. Post-publication verification

- [ ] Confirm intended repository visibility, license and publicly visible metadata, branches, tags, logs and artifacts from an unauthenticated perspective.
- [ ] Independently verify no repository or inherited self-hosted runner can execute untrusted fork jobs.
- [ ] Verify `main` rules and required checks, fork approval settings, workflow token privileges and SHA-pin enforcement. Test normal fork PR behavior with benign code in an authorized controlled scenario.
- [ ] Review fresh security/Dependabot alerts and repeat source, historical and dependency scans. Ensure no unexpected personal/confidential material is visible.
- [ ] Verify expected CI on main and a safe PR, confirm artifacts contain only numeric summaries, and confirm the production deployment workflow and secrets remain restricted.
