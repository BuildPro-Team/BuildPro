# Project Management — React implementation

Step 5 implements the approved Web workflows from [Issue #22](https://github.com/BuildPro-Team/BuildPro/issues/22), using the unchanged [nine-operation API](../architecture/PROJECT_MANAGEMENT_API_CONTRACT.md). Backend, React and Android-first Flutter Project Management are implemented. Step 7.1 audit corrections are implemented with local regression evidence; current-head CI is tracked in [Draft PR #24](https://github.com/BuildPro-Team/BuildPro/pull/24). Independent human review is pending; PR #24 remains Draft, Issue #22 Open, and no merge has been performed. [Flutter Knowledge Pack](PROJECT_MANAGEMENT_FLUTTER.md). PR #24 must remain draft; the Issue stays open.

## Architecture and screens

`App` retains AuthenticationGate and Account at `/`. A small History API adapter supports `/projects`, `/projects/:projectId`, restoration/deep links and back/forward without a router dependency. Only Account and Projects navigation is enabled. Issue #21 Catalog screens and Flutter files are untouched; future Catalog work must coordinate App/Layout and reuse the auth-owned transport.

The [feature module](../../web/src/features/project-management/README.md) separates validation, API DTO/revision parsing, cancellable read/write hooks and presentation. Manager list/create/detail/rename/complete/member roster/eligible picker/add/remove are implemented. Site Engineer and Procurement Officer have assigned read-only list/details. Multi-role users retain buyer capabilities; Supplier/Admin-only accounts have no general Project directory. These hints never grant server authorization.

List, roster and eligible picker use server search/sort/page/pageSize, loading/empty/error states and explicit refresh. Forms retain input on validation/uncertain failures, prevent duplicate submission and show sanitized feedback. Completed Projects remain readable with membership administration; no Task/procurement panels, deletion or reopening are introduced.

## API integration

| UI action | Method/path under `/api/v1` | Request/revision behavior |
| --- | --- | --- |
| List/search/filter/sort/page | GET `/projects` | Authorized DTO page only; no client global directory |
| Create | POST `/projects` | Exactly `{name}`; returned Project/ETag seeds detail once |
| Open/refresh | GET `/projects/{id}` | Strong quoted Project ETag bound to that ID |
| Rename | PATCH `/projects/{id}` | Exactly `{name}`; exact Project `If-Match`; unchanged response preserves token |
| Complete | POST `/projects/{id}/complete` | Explicit confirmation; `{expectedProjectRevision}` strips ETag quotes only |
| Roster | GET `/projects/{id}/members` | Manager-only; current buyer roles/date and exact row `etag`, including dormant associations |
| Eligible people | GET `/projects/{id}/eligible-members` | Manager-only; server-scoped candidates, search/page |
| Add | POST `/projects/{id}/members` | Exactly `{userId}`; header/body member token must agree |
| Remove | DELETE `/projects/{id}/members/{userId}` | Explicit confirmation; exact quoted member `If-Match`; no body |

## Security and state ownership

The existing `createAuthApi` is extended with `authenticated`; `AuthSession.request` is the single identity owner. Project code does not call the public HTTP health adapter. Same-origin HTTPS, HttpOnly Secure cookie, explicit CSRF, `credentials: same-origin`, no-store, redirect error, per-request 12-second maximum and AbortController remain mandatory. Unsafe calls obtain fresh in-memory CSRF after the current identity binding; it is never stored in a browser store. No new packages or bearer fallback are introduced.

Logout/account rebinding/session-generation changes abort private requests and remount the private workspace. Old success/401 responses cannot render or invalidate the next identity. Initial/expired-session restore hides private data; foreground background-validation outages preserve otherwise valid identity and edits. A current resource 401 delegates revalidation to the session owner. Resource 403/404 clears affected private views and management controls without global logout. Network/503 keeps the authenticated identity and offers explicit retry. The only persistent browser value remains the pre-existing non-secret logout-intent marker.

Project/member DTOs are copied through allowlists. Wrong-resource/missing/weak/wrong-kind ETags and malformed pages fail closed. Server error payloads are not rendered; known status/code and allowlisted field names select safe messages.

409/412/428 fetch current authorized state and require deliberate resubmission/new confirmation. Rename drafts survive that reconciliation. Removed/re-added grants require a new row token. CSRF-invalid refreshes only the security context; it never replays a business write. Unknown outcomes tell users to reload before another action. Manager self-removal does not remove organization-wide authority.

## Accessibility and verification

Native forms and labels, inline validation, status and alert announcements, visible focus, and native modal confirmations support keyboard use. Compact navigation contains focus when open and restores it on dismissal. The Web redesign implements English and Arabic interface text with left-to-right and right-to-left layouts. It preserves stored record titles in both languages. Project and catalog tables use labelled rows at phone widths, and quotation comparison retains a scrollable grid. Shared empty states, role covers, and shipment progress use the same visual components and tokens. Formal visual approval, assistive technology review, and physical-device verification remain separate. [Web presentation components](../../web/src/components/README.md)

Node adapter/session tests and synthetic Chromium browser tests distinguish isolated UI behavior from genuine backend proof. `web/e2e/live-projects.mjs` uses Firefox, actual HTTPS API traffic and no route mocks; `scripts/project-web-fixture/verify.py` creates fresh synthetic users/database on an explicitly verified owned private PostgreSQL 18 cluster. Certificates, keys, profile, private logs and random credentials stay in ignored owner-only artifacts. The CA is imported only into that test profile; TLS chain/hostname verification and proxy `secure: true` remain enabled. Created processes and the fresh database are removed on completion; existing databases are never reset.

### Reproduce the real check

Provide an already verified task-owned PostgreSQL 18 cluster with owner-only Unix socket, no TCP, exact owner/data-directory proof and a private `verified.json` next to its data directory under this worktree's ignored artifacts. A name prefix alone is rejected. Start that selected cluster explicitly; the harness does not start arbitrary clusters. Use a compatible local .NET SDK, NSS `certutil`, pinned Playwright Firefox and a built Web bundle. No global trust/tool changes are needed.

```sh
npm ci --prefix web
npm run build --prefix web
python3 scripts/project-web-fixture/verify.py \
  --cluster-proof artifacts/postgres22/verified.json \
  --dotnet artifacts/tools/dotnet/dotnet \
  --certutil artifacts/tools/nss-local/usr/bin/certutil \
  --browsers artifacts/browsers
```

Use `npm run test:projects:live` only with the orchestrator's owner-only fixture/profile/HTTPS environment. Failure diagnostics expose phase and bounded method/path/status metadata, never fill arguments, payloads, headers or Playwright call logs. Live screenshots contain only clearly synthetic Project data and wait for settled responsive navigation. Never commit private fixture files. Test CA semantics follow [Mozilla NSS](https://firefox-source-docs.mozilla.org/security/nss/runbooks/rootstore.html); the local extracted tool came from [Ubuntu NSS tools](https://packages.ubuntu.com/noble/libnss3-tools).

### Executed evidence — 2026-10-28

- `npm ci`: passed, no dependency/lockfile changes; audit found zero vulnerabilities.
- `npm run lint`: passed; one inherited `useApiHealth.js` warning, excluded from this task to preserve independent work.
- `npm test`: four test files pass. Explicit `node --test --test-isolation=none` run reports **43 individual tests, zero failures/skips**, including all existing auth tests.
- `npm run build`: passed, production bundle generated.
- `npm run test:browser`: **42 passed, zero failures/skips** in one final full-suite run, including 17 Authentication and 25 Project tests.
- Real HTTPS/PostgreSQL workflow: **passed**, nine actual operations, Manager create/rename/add/remove/complete/refresh/logout; Engineer/Procurement assigned read-only visibility; Supplier/Admin/foreign denial; removed Engineer loses list/detail access; completed membership administration; HttpOnly cookie/CSRF/no-storage checks and all five widths. Firefox 157 / Playwright 1.64.1, task-local .NET SDK 10.0.402, PostgreSQL 18.6, verified private Unix socket/no TCP. No mock routes/TLS bypass. The new database was dropped and only owned fixture processes stopped.
- Backend production code/schema unchanged. Test-only C# seed project Release build: zero warnings/errors. Step 4's **309 backend tests** remain historical evidence, with current CI reported separately in PR #24.

Initial checks exposed dialog Tab escape and duplicate denial announcements; both were fixed. An intermittent synthetic navigation failure was the helper checking for a menu before session restoration; it now waits for the authenticated shell. Strict TLS validation rejected the initial fixture CA for missing CA key usage; proper X.509 extensions fixed the fixture without bypassing verification. The initial live harness also navigated before server logout confirmation; waiting for the real 204 before account switching corrected that test race. The first Step 5 CI Web run caught the additional 428 test asserting request count before CSRF/PATCH finished; the test now awaits the rejected PATCH and fresh GET before checking deliberate retry. Final evidence follows these corrections; failed exploratory runs are not counted as passes.

## Step 6 — Flutter handoff

Implement Android-first list/search/status/sort/pagination, Manager create, scoped detail/rename/complete, Manager roster/eligible/add/remove and E/P read-only pages using these same nine DTOs/status codes/revisions. Reuse the existing Mobile auth/session owner, trusted HTTPS, OS-protected opaque bearer storage and generation-safe cancellation; browser cookies/CSRF are Web-specific. Never put bearer/credentials in ordinary preferences or logs. Preserve Account/logout and introduce guarded Project navigation with deep-link/back behavior. No Supplier/Admin-only directory, global users, Task panels or new fields.

Carry Project ETags with IDs, strip quotes only for completion, and carry row member ETags through confirmation. Keep completed membership administration and Manager self-removal semantics. Match Unicode/scalar validation, safe errors, uncertain outcomes and no write replay. Add adapter/controller/widget/navigation/role/revocation/race/conflict/accessibility/responsive tests, actual HTTPS/PostgreSQL workflows and native Android secure-store/full-flow evidence. Keep Issue #22 open and PR draft until remaining acceptance and human review are complete.

## Five graduation-defense questions

1. **Why a feature adapter plus auth-owned transport?** DTO/revision rules belong to Projects; cookie/CSRF/session identity belongs to the one existing authentication owner.
2. **Why no browser bearer or storage cache?** HttpOnly cookies keep the session secret outside JavaScript; scoped memory and generation cancellation prevent private data crossing identities.
3. **Does hiding a button authorize a Project?** No. The API rechecks current active identity, organization, role and resource membership on every request.
4. **Why two revision kinds and deliberate conflict recovery?** Project changes and membership grants are different resources. A stale member token must never remove a new grant; a write cannot be safely replayed without renewed intent.
5. **Why both synthetic and real browser tests?** Synthetic tests control races/errors precisely; trusted HTTPS/API/PostgreSQL tests prove cookies, CSRF, actual contracts and persistence. Neither substitutes for the other or for human review.
