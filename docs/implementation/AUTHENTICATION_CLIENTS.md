# Authentication clients — Engineering Knowledge Pack

Issue [#18](https://github.com/BuildPro-Team/BuildPro/issues/18), owner `alaa452`; implementation starts from verified main `a0a3905` after human merges of PRs #15/#16. [Plan](../ai/plans/18-authentication-clients.md), [accepted ADR-007 contract](../architecture/AUTHENTICATION_SESSION_CONTRACT.md), [UI foundations](../ui/BUILDPRO_DESIGN_SYSTEM.md). Other UI/authorization proposals keep their approval status.

## Result and key files

React and Android-first Flutter provide login, current-session restoration, a guarded account landing, logout and safe failure/retry states. No registration/recovery/MFA, role selector, procurement dashboard, offline writes, backend endpoint or schema change is added. Role labels describe server-provided assignments; they never grant resource access. Both clients remain English-only, matching the existing applications; RTL/localization delivery is not claimed.

| Responsibility | Web | Mobile |
| --- | --- | --- |
| HTTP boundary | [authApi.js](../../web/src/features/authentication/authApi.js) | [auth_api.dart](../../mobile/lib/features/authentication/data/auth_api.dart) |
| State/lifecycle | [authSession.js](../../web/src/features/authentication/authSession.js), [hook](../../web/src/features/authentication/useAuthSession.js) | [controller](../../mobile/lib/features/authentication/application/auth_controller.dart) |
| Storage | Server HttpOnly cookie; only a non-secret logout-intent flag is stored by JS | [credential_store.dart](../../mobile/lib/features/authentication/data/credential_store.dart) |
| UI / navigation | [AuthenticationGate](../../web/src/features/authentication/AuthenticationGate.jsx), [account](../../web/src/features/authentication/AccountPage.jsx), existing AppLayout | [AuthenticationGate/LoginForm/account](../../mobile/lib/features/authentication/presentation/auth_gate.dart), existing MaterialApp/theme |
| Tests | [Node tests](../../web/src/features/authentication), [rendered flows](../../web/e2e/auth.spec.js), [real browser check](../../web/e2e/live-auth.mjs) | [unit/widget tests](../../mobile/test/authentication), [real API check](../../mobile/integration/live_auth_test.dart), [native store](../../mobile/integration_test/secure_storage_test.dart), [full Android/API flow](../../mobile/integration_test/authentication_e2e_test.dart) |

## Walkthrough and session lifecycle

1. **Web startup:** GET `/api/v1/me` with same-origin credentials and no-store. A valid current DTO opens the account view. Anonymous/401 opens login. A network/503 failure gates private content and offers retry without discarding the cookie. Routes and browser back/refresh cannot render the previous private view after sign-out.
2. **Web login:** GET `/auth/csrf`, then POST `/auth/login` with exact email/password and `X-CSRF-TOKEN`. Password whitespace is preserved. The credential is Set-Cookie only; Web never calls Mobile login, sends Authorization, reads the session cookie, or persists the user/password/session DTO. CSRF stays in memory and is reacquired before each login/logout after identity changes. Failed login is never automatically replayed.
3. **Mobile startup/login:** read only the configured API origin's encrypted credential, then GET `/me`. Native login posts to `/auth/mobile/login` without Cookie/Authorization and saves the returned opaque bearer before publishing authenticated state. Storage failure attempts immediate server revocation and reports uncertainty if that fails. No plaintext or memory-only successful-login fallback exists.
4. **Revalidation:** Web checks on return to a visible/focused page; Flutter checks on app resume. Both can check at the persisted deadline and offer explicit session checks. These `/me` reads never renew activity. Client clocks do not decide backend validity, and clock skew does not create a polling loop. Current account information comes from the server, not locally cached role/tenant claims.
5. **Logout:** private content is hidden immediately. Web bootstraps a current/anonymous CSRF pair and requests revocation. If the server cannot confirm it, the HttpOnly cookie cannot be cleared by JS; a non-secret `buildpro.logoutPending=1` flag blocks automatic restoration across reloads/tabs until explicit login or confirmed retry. With browser storage disabled this guard is memory-only; the UI never promises remote revocation and browser restart may restore an unrevoked cookie. Mobile attempts server revocation and deletes the local credential even on network failure; after deletion it cannot retry with the forgotten secret. Report remote uncertainty until expiry/revocation rather than claiming global sign-out.
6. **Expiry/changes:** authoritative 401 removes current client auth state (and native stored credentials). Network errors/503 retain credentials behind a gated recovery screen. Password/role/status/org changes are enforced by the existing backend; clients do not extend the 30-minute idle/8-hour absolute defaults, rotate credentials, or call a refresh endpoint. In-flight requests and unreachable sessions after interrupted login retain ADR-007's documented limits.

Cancellation/version checks prevent late requests from reopening private content. Pending submissions are single-flight. Controlled fields, error labels/live regions, autofill hints, visible focus and 48px actions support accessible use; Flutter cancels autofill saving when the login form is disposed. Responsive Web tests cover 390/768/1024/1440px; Flutter includes a compact view and actual 2x system text scale. The supplied navy/amber tokens/theme are reused without inventing a logo or approving the entire proposed design system.

## Transport, storage and dependency decisions

All credential requests require HTTPS, exact configured origins and verified certificates. Web uses its own origin and `/api/v1`; the public health client's HTTP development URL is deliberately not reused. Native requests disable redirects, send bearer only to the configured HTTPS origin and have no cookie jar/fallback. Query-string credentials and submitted actor/role/org fields are absent.

Reviewed/pinned `flutter_secure_storage` 11.2.0 uses Android Keystore-protected RSA-OAEP/AES-GCM defaults; hardware backing depends on the device. Use a dedicated namespace, an origin-bound key and `resetOnError: false`; a storage problem must not silently erase credentials or trigger plaintext fallback. The pinned Flutter minimum SDK is 24, compatible with the plugin. Manifest/Android extraction rules exclude credential preferences from cloud/device-transfer backups. Changing API origin selects a different stored credential, preventing dev/staging/production credential forwarding. Source: [package](https://pub.dev/packages/flutter_secure_storage), [pinned options](https://github.com/juliansteenbakker/flutter_secure_storage/blob/flutter_secure_storage-v11.2.0/flutter_secure_storage/lib/options/android_options.dart).

Reviewed `@playwright/test` 1.64.1 is development-only and supports Node 24; no Web runtime package/router/state framework was added. Flutter's SDK `integration_test` drives native checks. CI's maintained emulator runner is pinned to `a421e43855164a8197daf9d8d40fe71c6996bb0d` (v2); it gets no real account secrets and runs only on an isolated job with contents-read permission and a time limit. [Action source](https://github.com/ReactiveCircus/android-emulator-runner/tree/a421e43855164a8197daf9d8d40fe71c6996bb0d).

## Trusted development setup

For Web, use a trusted HTTPS frontend/API deployment or the reviewed Vite development/preview proxy. Set server-only `BUILDPRO_WEB_TLS_CERT`, `BUILDPRO_WEB_TLS_KEY`, `BUILDPRO_API_ORIGIN` (HTTPS origin only), and optionally `BUILDPRO_API_CA` for a deliberately trusted local CA. Both certificate/key paths must be set together. Keep private keys and local environment files ignored. The proxy verifies upstream certificates and preserves Host/Origin; it does not rewrite session cookies or trust forwarded headers. Trust the development CA explicitly in the testing browser/profile; never disable TLS checks. Production reverse-proxy/key/certificate provisioning remains an operator responsibility.

For Mobile, set `API_BASE_URL` with `--dart-define` to the approved HTTPS API origin trusted by Android. The old health-shell HTTP default is rejected for authentication. Real devices require their authorized reachable HTTPS origin and certificate trust. The normal application does not install roots, accept invalid certificates or contain test CA material. Native integration tests alone inject their disposable CA into an isolated test HTTP client with chain/hostname validation enabled.

## Executed local verification and CI gates

| Check | Evidence |
| --- | --- |
| Web dependency restore / `npm run check` | Passed; lint/test/build. One pre-existing `useApiHealth` lint warning remains outside this feature |
| Node tests with test isolation disabled | 18 passed, no failures/skips |
| Rendered Playwright authentication | 11 passed; four widths, keyboard/validation, cookies/storage, restoration/logout and 400/401/403/429/503/offline UX |
| Flutter SDK / dependencies | Official tag `3.47.7`, Dart `3.13.5` initialized in an ignored task-local SDK; committed pins/global SDK unchanged |
| `flutter analyze`; `flutter test` | 25 unit/widget tests passed; final analyzer result is recorded in the PR handoff |
| Real Web browser → API | Passed using a private CA-trusted Firefox profile: login/CSRF, Secure/HttpOnly cookie, refresh restoration, logout, revoked-cookie replay. TLS checks enabled |
| Real Mobile adapter/controller → API | Passed using the same disposable backend and an explicit trusted CA: bearer login, restoration, logout, revoked-token 401. This local check substitutes test storage; it is not OS/device proof |
| Native local build/device | Blocked: host lacks a usable Android SDK/adb/emulator. No global tools/pins were changed to bypass it |
| Native CI | Required gate: real Android OS-store round trip and full app login → encrypted storage → reopened controller → logout → revoked-token rejection against the isolated real HTTPS backend. See PR checks for actual result; configuration is not execution evidence |
| Test-only fixture helper | Existing Identity operations/migrations only, no backend runtime/source/schema changes; compiled independently before publication |

The local fixture used a newly created owned `buildpro_test_clients18` database in the previously owned private PostgreSQL 18.6 cluster. UID, exact data directory, disabled TCP listener, version and database owner were checked before mutations; only synthetic accounts were seeded through existing Identity guards. CI verifies the newly created PostgreSQL 18 service-container identity and loopback port mapping, then checks database owner/version/data directory before applying existing migrations. Neither path touches `buildpro_dev`, shared or production databases. No credentials, keys, connection values or credential-bearing browser traces are committed. CI generates random disposable credentials; test-only APK inputs never contain production credentials.

Browser fixture tests are explicitly mocked transport contracts. Live checks are separate opt-in commands: `npm run test:live` with a private trusted profile/fixture, and `flutter test integration/live_auth_test.dart` with a private fixture/CA. Native integration tests run with `flutter test integration_test/secure_storage_test.dart -d <android-device>`; the full live Android test requires the isolated CI fixture defines file. Do not substitute a real account/database. Credential-bearing logs/traces/screenshots are disabled; the captured login views contained no credentials.

## Graduation-defense questions

1. **Why cookies on Web and bearer on Mobile?** Browser credentials stay HttpOnly with CSRF protection; native code uses OS-protected storage and explicit bearer headers. Both reference the same server-owned opaque session model.
2. **Why is CSRF still required with SameSite?** SameSite is defense in depth. Login/logout and unsafe ambient-cookie operations require identity-bound antiforgery tokens; native bearer-only calls have no ambient cookie authority.
3. **What happens when the server is unreachable?** Hide private content during failed validation, retain otherwise valid credentials, offer safe retry and distinguish local logout from confirmed remote revocation. Never replay login/business writes automatically.
4. **Can a role displayed by the client authorize a purchase?** No. Every backend action must check current identity, role AND organization/Project/resource scope. A platform account or Supplier invitation creates no implicit tenant grant.
5. **How do tests prove security rather than a happy-path mock?** Layered negative/cancellation/outage tests, rendered UI tests, strict real HTTPS/API replay checks and Android native-store/full-flow CI tests have separate evidence. A configured or skipped check is not a pass; human review and deployment trust remain separate gates.
