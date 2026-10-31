# Project Management — Flutter implementation

Step 6 implements the Android-first client for the unchanged [approved nine-operation API](../architecture/PROJECT_MANAGEMENT_API_CONTRACT.md). [Issue #22](https://github.com/BuildPro-Team/BuildPro/issues/22) stays open and [PR #24](https://github.com/BuildPro-Team/BuildPro/pull/24) stays draft for Step 7 independent review. Code, local tests and native verification are separate evidence; consult the PR's current-head CI conclusions before calling native acceptance complete.

Step 7.1 corrects the Step 7 F1 private-dialog finding: Project confirmations explicitly use the authenticated private Navigator (`useRootNavigator: false`), including their Cancel/confirm pop operations. Local verification passes: 96 Flutter tests (22 new dialog regressions), the unchanged four Step 7 privacy reproductions, analysis and formatting. Current-head CI/native results are tracked in Draft PR #24; historical Step 6 results below are preserved. Independent human review remains pending, PR #24 Draft and Issue #22 Open; no merge has been performed.

## Architecture and ownership

`BuildProApp` owns one `AuthController`, one auth-bound `ProjectApi` and one root `AuthenticationGate`. A root Navigator supplies login/tooltip/selection overlays; the authenticated subtree contains a disposable private Navigator with Android back dispatch. Routes never create another gate or restore independently. Home/login, Project list/create/detail are guarded; member administration is inside authorized details. Unknown IDs/actions and Supplier/Admin-only deep links cannot dispatch Project requests.

The private Navigator and in-memory Project controllers are discarded on logout, session/identity generation changes and foreground validation. Account switching resets the entry route to Account. Anonymous initial Project links wait for successful authentication. Android inactive/paused state obscures private content, cancels resources and validates on resume. No persistent Project navigation/data cache or offline writes.

`MobileAuthApi` implements the additional authenticated resource interface without changing `AuthApi`'s existing login/me/logout/close testing contract. `AuthController.request` privately binds the bearer; feature code never receives it. Restores are single-flight within their generation; an older restore cannot suppress a new identity validation. A current resource 401 hides data and completes secure-store deletion under the existing sign-in block. Old 401/success results cannot clear the next identity's token or populate its views. Failed deletion keeps the security block. Resource 403/404 is not global logout; network/503 keeps otherwise valid credentials.

Main files: [app](../../mobile/lib/app/build_pro_app.dart), [auth owner](../../mobile/lib/features/authentication/application/auth_controller.dart), [transport](../../mobile/lib/features/authentication/data/authenticated_transport.dart), [Project module](../../mobile/lib/features/project_management/README.md). Existing theme, Android origin-bound secure storage and manifests are preserved; no dependency/lockfile/schema/API/Web changes.

## Screens and API handling

| UI / API under `/api/v1` | Behavior |
| --- | --- |
| List — GET `/projects` | Authorized name/status/date cards; literal search, ACTIVE/COMPLETED filter, name direction, server page/pageSize, loading/empty/safe error/manual refresh |
| Create — POST `/projects` | Manager-only `{name}`; approved scalar/trim/control validation, server field error, retained input, duplicate protection; server controls ownership/IDs/times/creator grant |
| Detail — GET `/projects/{id}` | Strong Project ETag stored with parsed Project ID; created result seeds only its new route; authorized E/P read-only |
| Rename — PATCH `/projects/{id}` | Manager/ACTIVE; exactly `{name}` and exact quoted Project If-Match; preserve no-op tag and unsaved draft on reconciliation |
| Complete — POST `/projects/{id}/complete` | Manager/ACTIVE; explicit confirmation; `{expectedProjectRevision}` strips surrounding ETag quotes only; terminal business read-only |
| Roster — GET `/projects/{id}/members` | Manager-only paged/searchable name/current buyer-role labels/join date; exact quoted member token; dormant associations remain visible without implying active access |
| Eligible — GET `/projects/{id}/eligible-members` | Manager-only scoped server candidates/search/page; no global directory, organization picker or private identity details |
| Add — POST `/projects/{id}/members` | Exactly `{userId}`; validate resource binding and matching body/header member tag; refresh roster and selector |
| Remove — DELETE `/projects/{id}/members/{userId}` | Explicit confirmation and exact quoted row If-Match, no body; 204 required; removed/re-added grant needs new token and confirmation |

Membership administration remains available on COMPLETED Projects; Manager self-removal does not remove organization-wide Manager authority. Role hints combine approved buyer capabilities but never override backend tenant/resource scope. Supplier/Admin-only accounts get no general directory. No Task, procurement, Catalog, reopening, cancellation, deletion or extra business fields.

`ProjectApi` copies strict typed DTOs, verifies UUIDs/UTC dates/page shapes and resource-bound strong tag kinds. Query validation matches approved Unicode/search/offset limits. Known status/code plus allowlisted field names produce safe 400/401/403/404/409/412/422/428/503/timeout/malformed-response feedback; arbitrary server text is never displayed. No redirects, cookies, CSRF, health HTTP fallback or business-write replay. Native requests use trusted HTTPS, opaque bearer, no-store and bounded deadlines (maximum 12 seconds). Abortable requests and scoped controller disposal cancel obsolete work.

409/412/428 reload authorized current state and require deliberate resubmission/confirmation. Rename text survives that reload; a stale deletion cannot target a re-added grant. Unknown write outcomes explicitly require reload/reconciliation and never report false success.

## UX and accessibility

Material 3 and existing navy/amber theme; no authentication redesign. Scrollable narrow-phone forms/lists, native labels/validation/live announcements, standard AlertDialog confirmations with initial Cancel focus, pending controls, keyboard actions and Android back handling. Tests cover 320/390px, doubled text and keyboard layout without RenderFlex overflow. Screen-reader certification, iOS, RTL/localization, formal visual-system sign-off and physical-device coverage are not claimed.

## Verification and native fixture

Local verified toolchain: task-local Flutter **3.47.7 / Dart 3.13.5**, copied independently from an existing compatible SDK; global Flutter and original checkout untouched. No packages were added and the lockfile is unchanged.

| Actual local check | Result |
| --- | --- |
| `flutter pub get` through ignored task SDK runner | Passed |
| `dart format --output=none --set-exit-if-changed .` in Mobile | Passed; 38 Dart files, zero changes |
| `flutter analyze --no-pub` | Passed, no issues |
| `flutter test --no-pub --reporter expanded` | **74 passed, 0 failed/skipped**, including existing Authentication/secure-store/status regressions and new API/controller/widget cases |
| `python3 -B -m unittest discover -s scripts/client-auth-fixture -p 'test_*.py'` | **8 passed**; deadlines/interruption/process ownership/redaction, including Project fixture identities |
| Additive native seed project Release build | Passed, zero warnings/errors; no local database execution |
| Native Android / real HTTPS / PostgreSQL | Existing Mobile CI job runs all three native tests; current-head result is recorded in PR #24 and the Step 6 report. A configured test or widget pass is not a native pass. |

Local host has no usable KVM Android device; native proof therefore comes from the actual CI emulator. The existing Mobile job now invokes [Project fixture composition](../../scripts/project-mobile-fixture/start.py), then the existing bounded/redacted [native runner](../../scripts/client-auth-fixture/run_android.py) runs secure-storage, Authentication and [Project end-to-end](../../mobile/integration_test/projects_e2e_test.dart) tests. Its job budget is 45 minutes for three bounded native builds/runs; individual deadlines remain enforced.

The base auth seeder/start files are unchanged because concurrent Issue #21 also extends them. The additive Project fixture rechecks fresh CI container identity, PostgreSQL 18 image/port mapping, exact database owner/data directory, expected construction organization and unused Project fixture state. It adds synthetic E/P/Supplier/Admin/foreign users without resetting data, migrations, production startup or shared databases. Random credentials/defines/CA remain owner-only ephemeral runner files. Existing fixture stop/container teardown cleans only owned resources.

The native test uses actual API calls and Android protected storage, not mocks. It checks Manager create/rename/member grants, E/P read-only visibility, Supplier/Admin/foreign denial, conditional member removal and lost access, completion/immutability/completed membership administration, app/controller reopen from the OS store, logout/private stack clearing and revoked bearer rejection. Its test-only `SecurityContext` trusts only the disposable CA and keeps chain/hostname validation enabled. Production network configuration/TLS is never weakened. Secrets remain private to auth/store transport; failure output is phase-only plus sanitized runner progress, without payloads/fill arguments/tokens. Reopen evidence recreates app/auth state and revalidates `/me`; it is not an adb cold-process-restart certification.

Run normal checks from Mobile using the pinned SDK. Native execution requires the verified ephemeral CI PostgreSQL/HTTPS fixture, KVM Android API 35 emulator and private defines generated by that fixture; do not run its CI-only setup against local/shared data or put test defines into release builds. The backend and React regression conclusions belong to the same current-head workflows, not historical Step 4/5 results.

During implementation, widget tests caught a missing login Overlay when the gate initially wrapped every Navigator; a root Overlay plus one disposable private Navigator corrected it. Tests also separated actual buttons from identically named app-bar titles, checked Android inactive→paused→resumed behavior and caught a stale-restore suppression race before publication. Final passing results follow these corrections.

The first native Project run reached its final logout phase, but dispatching Android Back at the login root dismissed the Activity before the test could report completion. The native test now checks the actual root Navigator's exhausted stack with `canPop`/`maybePop` without closing its host; widget tests retain platform back dispatch coverage. This failed native attempt is not counted as a pass; the corrected current-head CI result is recorded in PR #24 and the Step 6 report.

## Step 7 handoff and five defense questions

Independent review must assess the entire Issue diff, server scope/invariants, migration ordering, both clients' auth/revision/navigation/race/error behavior, native/real-HTTPS evidence and every current-head CI conclusion. Review shared CI/docs/navigation integration with Issue #21 without overwriting its branch. Human approval is separate; keep PR draft/Issue open and never auto-merge.

1. **Why one root auth owner?** Credential revocation/storage and session generation must have one authority; pushing a route must not start a second restore or store.
2. **Why a private Navigator inside the gate?** It preserves Flutter's login Overlay and Android back behavior while making the whole private stack disposable on identity changes.
3. **Why bearer rather than Web CSRF/cookies?** The approved native transport uses an explicit opaque credential from Android protected storage and has no ambient browser-cookie authority.
4. **Why separate Project/member revisions?** They protect different resources; a new membership grant must survive an old removal confirmation. Conflicts require fresh state and intent, never replay.
5. **What proves integration?** Deterministic tests control races and invalid responses; native CI separately proves actual HTTPS/PostgreSQL, Android storage, reopen and revocation. Neither replaces independent human review.
