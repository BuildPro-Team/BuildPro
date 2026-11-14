# Material Catalog Flutter — Engineering Knowledge Pack

Issue [#21](https://github.com/BuildPro-Team/BuildPro/issues/21), parent [#12](https://github.com/BuildPro-Team/BuildPro/issues/12). This record describes the Android-first Flutter slice merged through [PR #29](https://github.com/BuildPro-Team/BuildPro/pull/29). The backend contract, [SEC-08](../architecture/SECURITY_AND_AUTHORIZATION.md#431-sec-08--global-shared-material-catalog) and [database contract](../design/MATERIAL_CATALOG_DATABASE_CONTRACT.md) remain authoritative.

## Architecture and main files

The feature follows `Authentication → authenticated transport → Catalog API → controller → workspace/editor`. Authentication remains the only owner of the bearer session and secure storage. The feature adds no credential store, backend entity, migration or dependency.

| Responsibility | Main files |
| --- | --- |
| Models, pages, queries and PATCH presence semantics | `mobile/lib/features/material_management/data/material_catalog_models.dart`, `material_catalog_query.dart`, `material_catalog_patch.dart` |
| Strong resource-specific ETags and safe failures | `material_catalog_etag.dart`, `material_catalog_failure.dart` |
| Eight REST operations and strict response parsing | `material_catalog_api.dart` |
| Authentication-owned request adapter | `authenticated_catalog_transport.dart`, `catalog_transport.dart` |
| Session-aware state and cancellation | `application/material_catalog_controller.dart` |
| Validation and Unicode scalar limits | `application/material_catalog_validation.dart` |
| Private navigation, browse workspace and create/edit forms | `presentation/authenticated_material_catalog.dart`, `material_catalog_workspace.dart`, `material_catalog_editor.dart` |
| Unit/widget and native HTTPS evidence | `mobile/test/material_management`, `mobile/integration_test/material_catalog_e2e_test.dart` |

## API, authentication and HTTPS flow

`HttpMaterialCatalogApi` implements the same eight merged operations used by Web: category list/detail/create/PATCH and material list/detail/create/PATCH under `/api/v1`. It accepts only relative Catalog paths and delegates every request to `AuthController.request()` through `AuthenticatedCatalogTransport`. The root Authentication controller owns the opaque bearer session, origin-bound Android protected storage, HTTPS origin and request cancellation.

Production code does not trust test certificates or disable TLS verification. The native CI harness creates a short-lived disposable CA, injects it only into the test HTTP client, uses an isolated PostgreSQL 18 fixture and Android Emulator host routing, then removes owned resources. Credentials are synthetic, passed at runtime and redacted by the runner; they are not committed or logged.

## State, navigation and UI

Eligible authenticated users receive private Material Catalog navigation. The workspace provides:

- material/category lists and details;
- name-only material search, independent category search, category filtering, allowlisted sorting and pagination;
- loading, refreshing, empty, denied, unavailable and retry states;
- responsive layouts and semantic labels based on the existing Flutter theme;
- Procurement Officer category/material create and edit forms with retained drafts and field feedback.

`MaterialCatalogController` owns query state, detail state, complete category options, editor state and independent cancellation epochs. Logout, identity replacement, role loss, app pause and workspace disposal invalidate outstanding work and clear private data. Late responses cannot restore state belonging to an obsolete session.

## SEC-08 authorization

| Effective role | Browse | Create/edit |
| --- | --- | --- |
| `MANAGER` | Yes | No |
| `SITE_ENGINEER` | Yes | No |
| `PROCUREMENT_OFFICER` | Yes | Yes |
| `SUPPLIER` | Yes | No |
| `SYSTEM_ADMINISTRATOR` alone | No implicit access | No implicit access |

The UI is a projection of current server-returned roles, not an authorization boundary. Direct requests are still decided by the backend. Multi-role users retain Procurement Officer management only while that effective role remains present. No organization ownership is added because the approved catalog is global.

## Validation, concurrency and failures

Client validation mirrors the approved limits without replacing the server: canonical boundary trimming, Unicode scalar counting, category name 100, material name 200, default unit 32 with C0/C1 rejection, nullable specification 2000, valid UUID category identity and embedded NUL/invalid-Unicode rejection. PATCH models distinguish an omitted field from explicit `null` specification and reject normalized no-op writes.

Detail/create responses require a quoted strong `mc-v1` or `m-v1` ETag bound to the resource type and identity. PATCH sends the current `If-Match`; it is never blindly retried. `409`, `412` and `428` preserve the draft and require user-directed reconciliation. Safe mappings cover `400`, `401`, `403`, `404`, `409`, `412`, `413`, `415`, `422`, `428`, `503`, timeout, cancellation, malformed response and ambiguous write outcome without exposing raw server details.

## Verification evidence

- [Flutter feature CI run 43627628825](https://github.com/BuildPro-Team/BuildPro/actions/runs/43627628825) completed successfully at commit `3527ce19a25441f8398ee57d4dfdb4cdbf2a9060`. Backend, Web, Mobile, Web Material Catalog Live HTTPS and Mobile Material Catalog Live HTTPS jobs all passed.
- [Post-merge main CI run 43635839819](https://github.com/BuildPro-Team/BuildPro/actions/runs/43635839819) completed successfully at `de43b2c8cfc2eecbb91f15c82293d8b271c9cade`, including `flutter analyze`, `flutter test`, Android Authentication/Project integration and Android Material Catalog over real HTTPS.
- [Post-merge AI Setup run 43635839816](https://github.com/BuildPro-Team/BuildPro/actions/runs/43635839816) completed successfully.
- The native Catalog scenario exercises login, list/detail/search/filter/pagination, category/material create and update, persisted read-after-write, stale `If-Match` rejection, logout/revocation cleanup, read-only Manager/Site Engineer/Supplier access and System Administrator-only denial.

These are automated emulator/CI results. They do not demonstrate a manual physical-device walkthrough, manual visual QA, iOS behavior or offline operation.

## Known boundaries and process note

- DELETE and SupplierMaterial management are not implemented.
- Offline writes/synchronization and iOS delivery are not implemented.
- Manual physical-device and manual accessibility/visual review are not recorded.
- PR #29 was merged without a GitHub-recorded `APPROVED` review. A later independent post-merge review may assess the code, but cannot be represented as pre-merge approval. Team acknowledgment of this process deviation remains required.

## Graduation-defense questions

1. **Why does the Catalog transport not store its own bearer token?** Authentication must have one owner. Reusing `AuthController.request()` preserves origin binding, session revocation, cancellation and secure-storage rules without duplicating credentials.
2. **How does the app avoid showing another user's late response?** Each operation has cancellation and epoch ownership tied to the current session generation. Identity/role/lifecycle changes invalidate prior owners before clearing private state.
3. **Why is `If-Match` required for edits?** The ETag represents the exact resource revision. Mandatory conditional writes prevent a stale mobile draft from silently overwriting a newer server value.
4. **Why distinguish omitted PATCH fields from explicit `null`?** Omission means “leave unchanged”; explicit `null` is the approved way to clear the optional specification. Collapsing them would corrupt update intent.
5. **Why are read-only controls hidden if the backend already checks roles?** Hiding controls provides accurate UX, while backend authorization remains mandatory against forged or stale clients. Native tests exercise both UI projection and direct denied requests.
6. **What does the real HTTPS test prove that widget tests do not?** It proves the Android client, Authentication-owned bearer transport, TLS trust, ASP.NET Core API, migrations and PostgreSQL persistence work together. It still does not replace manual physical-device UX review.
