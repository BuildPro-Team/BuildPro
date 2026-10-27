# Issue #18 — Authentication clients

Owner: alaa452. Assigned 2026-10-25. Branch: `feature/18-authentication-clients`, permanent sibling worktree from verified main `a0a3905` (PRs #15 and #16 human-merged). Original seven edits stay excluded. [Issue #18](https://github.com/BuildPro-Team/BuildPro/issues/18), [ADR-007 contract](../../architecture/AUTHENTICATION_SESSION_CONTRACT.md), [UI foundations](../../ui/BUILDPRO_DESIGN_SYSTEM.md).

## Scope and implementation sequence

1. Reuse existing React components/tokens and Flutter theme. Use AuthenticationSplit on Web and a compact full-screen Mobile form. Keep the design system's proposed status; no new branding, roles, dashboards or procurement grants.
2. Web: same-origin HTTPS-only cookie client, memory-only CSRF, guarded auth state and navigation, restore/revalidation, explicit logout/uncertainty, safe errors and accessible responsive login/workspace. No browser session credentials in JavaScript storage. No routing/state framework is needed for the current shell.
3. Mobile: HTTPS-only no-redirect bearer adapter, injectable OS credential store, session state/restore/logout, protected navigation and lifecycle-safe widgets. Never fall back to plaintext/cookies; storage-write failure revokes the just-issued session when possible. Retain credentials on network/503 and clear on 401/logout. No backend/schema changes.
4. Test pure API/state logic, rendered Web flows, Flutter state/network/widgets/secure-storage boundary and real API integration where verified TLS/disposable fixtures are available. Record actual device/TLS/tooling gaps; use a draft if essential verification remains blocked.
5. Review security, API compatibility and representative UI sizes; update evidence and Engineering Knowledge Pack with lifecycle, trade-offs, failure modes and five defense questions. Publish focused feature commits and one PR to main; never merge.

## Dependency review

- `flutter_secure_storage` 11.2.0 selected after reviewing publisher/repository, current stable release, SDK constraints, Android cipher defaults, namespace/reset options and backup requirements. Pin the new dependency; use its Android Keystore-backed RSA-OAEP/AES-GCM defaults with reset-on-error disabled, a dedicated namespace and explicit backup exclusion. No biometric requirement or plaintext fallback is introduced. Android compatibility must be checked against this project's Flutter minimum and build configuration. Device verification remains separate from mocks.
- Browser behavioral tests: reviewed `@playwright/test` 1.64.1, a maintained Microsoft development-only dependency compatible with Node 24. No new Web runtime packages. Keep traces/screenshots of credential-bearing integration disabled; test fixtures use synthetic accounts only.
- Flutter SDK `integration_test` provides the native store round-trip check. The reviewed emulator runner action is pinned to commit `a421e43855164a8197daf9d8d40fe71c6996bb0d` (v2), runs Android API 35 on an isolated CI runner with contents-read permissions and a 30-minute job limit, and uses an independent test storage namespace. No real account secret is supplied to that job.
- Host Flutter 3.44.8 / Dart 3.12.2 does not satisfy committed Flutter 3.47.7 / Dart ^3.13.5. Obtain an isolated pinned SDK without changing global tools or pins; official archive requests failed, but the exact official tag was cloned and initialized successfully as an ignored task-local SDK (Flutter 3.47.7 / Dart 3.13.5). Android SDK directories exist but adb/emulator executables are unavailable.

Sources: [storage package](https://pub.dev/packages/flutter_secure_storage), [pinned options](https://github.com/juliansteenbakker/flutter_secure_storage/blob/flutter_secure_storage-v11.2.0/flutter_secure_storage/lib/options/android_options.dart), [pinned manifest](https://github.com/juliansteenbakker/flutter_secure_storage/blob/flutter_secure_storage-v11.2.0/flutter_secure_storage/pubspec.yaml), [Playwright](https://www.npmjs.com/package/@playwright/test).

## Acceptance/evidence map

Progress (completion pass 2026-10-27): Web restore/lint/build, 22 Node tests, 17 rendered browser tests and 27 Flutter unit/widget tests passed. Analysis is clean. Backend restore/build and all 27 unit + 92 API/PostgreSQL tests passed with zero skips. Real HTTPS Web and Mobile bearer integration passed on the verified disposable target. Native OS-store verification is configured in CI; local Android SDK/device tools remain unavailable. See the final evidence report for current gate status.

| Issue criterion | Implementation/check path |
| --- | --- |
| Web real login / CSRF / cookie | API adapter, auth gate, rendered form and verified real API fixture |
| Mobile real bearer / OS storage | HTTP adapter, secure store, controller, widget tests and device evidence separately |
| No credential leaks/carrier confusion | Restricted transports/origins/redirects, no token in Web DTO/storage, safe errors and credential-safe tests |
| Restore / protected navigation | `/me` startup/focus/resume and fail-closed navigation/state tests |
| Logout / uncertainty | Server revocation, cleared private view/local bearer, retry and outage tests |
| Error/expiry handling | 400/401/403/429/503/network cases; no automatic write retries |
| 401 versus transient failure | Invalidate only authoritative 401; retain credential on network/503 with private UI gated |
| Responsive/accessibility | Labels/autofill/keyboard/focus, 390/768/1024/1440 Web and compact Flutter checks; no new RTL claim |
| No bypass or new permissions | Existing backend contract only, no fake runtime auth or demo credentials |
| Checks/security/manual evidence | Exact commands/results and gaps in verification report |
| Knowledge Pack and PR | Client flow, key files, lifecycle/failure notes, five defense questions, Issue-linked feature PR |


## Completion pass — 2026-10-25

Reverified main `a0a3905` and PR HEAD `3303896`; preserve the existing feature/worktree and seven original changes. Run `40200626225` ended with an external runner shutdown, not a recorded assertion or the 30-minute job limit. Native stdout buffering obscured progress. The provider's underlying shutdown cause is unknown.

Plan: reproduce and fix Mobile logout-uncertainty/credential-deletion races with targeted tests; bound native test bodies and command runtime, stream redacted progress, and terminate owned child processes on timeout/signal. Review both clients and unchanged ADR-007 contracts. Re-execute backend, Web, Flutter, real HTTPS and native CI checks; update the Knowledge Pack with exact results and reproducible commands. No endpoint, schema or authentication architecture change. Publish focused commits to the existing branch/PR; no merge or history rewrite.

Completion results: both Mobile regressions reproduced before the fix and passed afterwards. Native runner verification: seven tests passed, including streamed progress before child exit, redaction, actual timeout/interruption cleanup and refusal to signal another program. Real HTTPS Web and Mobile adapter/controller checks passed again against a newly verified owned PostgreSQL 18.6 cluster with separate backend/client databases. The browser-preview CA was preserved; a compatible disposable test CA avoided Dart's unsupported IP-name-constraint error without a TLS bypass. Local Android SDK/device execution remains unavailable; final native CI is a required publication gate. Reproducible Web/Android steps, security boundaries and current evidence are in the [Knowledge Pack](../../implementation/AUTHENTICATION_CLIENTS.md). No backend API/schema or production authentication change.
