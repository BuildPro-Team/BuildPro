# BuildPro — Supplier Catalog Contract (Issue #33)

> **STATUS: PROPOSED — INDEPENDENT REVIEW PENDING**
>
> **Owner:** [alaa452](https://github.com/alaa452) · **Independent reviewer:** [Ahmad501-ai](https://github.com/Ahmad501-ai)
>
> **Issue:** [#33](https://github.com/BuildPro-Team/BuildPro/issues/33) · **Reviewed base:** `9da1fbca2aac75aa4a6b0a352f8cb1b7e3861151`

## 0. Authority, scope and gates

The [authority index](../ai/SOURCE_OF_TRUTH.md) governs this proposal. The [scope baseline](../requirements/SCOPE_BASELINE.md) includes the Supplier Store and Catalog. The [ERD](ERD.puml) and [Data Dictionary](DATA_DICTIONARY.md#11-supplier) define `Supplier` and `SupplierMaterial`. Neither is present in the [current EF model](../../backend/src/BuildPro.Infrastructure/Persistence/BuildProDbContext.cs). The [business API plan](../architecture/API_CONTRACT_PLAN.md#43-materials-and-supplier-catalog) describes candidate routes.

- The scope covers supplier profiles, organization-owned listings and explicitly authorized buyer discovery on ASP.NET Core, PostgreSQL, React and Android-first Flutter.
- [SEC-08](../architecture/SECURITY_AND_AUTHORIZATION.md#431-sec-08--global-shared-material-catalog) governs the separate global `MaterialCategory` and `Material` records. A listing references an existing global Material and adds supplier-specific metadata only.
- Prices, stock quantities, currency, unit overrides, brand entities, quotations, RFQ invitations, purchase orders and Project access are outside this feature. Availability is informational.
- Design review may proceed. Implementation requires recorded product decisions, independent contract review and [#31 QA acceptance](https://github.com/BuildPro-Team/BuildPro/issues/31#issuecomment-6950929582). [#32](https://github.com/BuildPro-Team/BuildPro/issues/32) tracks the outstanding merge governance work.

## 1. Proposed product decisions (S33-01 — S33-07)

Each recommendation requires a recorded product or team decision and independent technical review before implementation of the affected behavior.

| ID | Proposed MVP option | Required specific acceptance / concern |
|---|---|---|
| **S33-01** | Authenticated, active Supplier-role user in an existing active Supplier-type Organization may self-create **one** `Supplier` profile scoped to their own Organization; The caller supplies `companyName` as a display name independent of the Organization name. The server derives tenant, supplier and actor identity. | Confirm supplier bootstrap is authorized without a separate administration workflow, and whether `companyName` is independent of Organization name. |
| **S33-02** | `Supplier.status` is `ACTIVE` or `INACTIVE`, initially `ACTIVE`; eligible users in the owning Supplier Organization may control catalog visibility and editability through activation and deactivation. Inactive profiles are not discoverable and their listings cannot be edited. | **Explicitly confirm** that self-activation is acceptable; this does **not** mean verified supplier, credit approval or platform identity verification. |
| **S33-03** | At most one listing per `(supplier_id, material_id)`; optional `supplier_product_code` unique per supplier when present, after approved canonicalization/case comparison. No multi-SKU product variants in MVP. | Approve `UNIQUE(supplier_id, material_id)` despite CAT-04 currently prohibiting this index before a decision. Confirm the SKU normalization and comparison rules below. |
| **S33-04** | Nullable `availability_status`: `AVAILABLE`, `UNAVAILABLE`, `null` (unspecified). All three may be shown in the *authorized* buyer discovery result while active. | Affirm `null` meaning and no implicit draft/published row state. No binding quotation, availability guarantee or inventory count. |
| **S33-05** | Eligible active `PROCUREMENT_OFFICER` in an active construction company may search active Supplier profiles and selected noncommercial listing fields, without prior RFQ invitation. Supplier users only manage their own private profile/listings. | **BLOCKING POLICY RECONCILIATION:** [D06](DECISIONS.md#d06--supplier-resource-access), [TB-03](../architecture/SECURITY_AND_AUTHORIZATION.md) and [ID-10](DATABASE_RULES_AND_CONSTRAINTS.md#4-organization-accounts-roles-and-project-membership) require explicit resource scope across organizations. Record a limited pre-RFQ discovery policy compatible with those rules **or choose discovery constrained to an authorized relationship**. The proposed grant is for procurement discovery and covers only eligible P, active supplier organizations and profiles, and the buyer DTOs below. Project, invitation, quotation, PO and delivery authorization stay separate. Confirm the proposed exclusion of Manager detail reads, which the older API plan includes. |
| **S33-06** | Existing `supplier_id` and `material_id` immutable; support edits to permitted metadata; no physical delete of Supplier/listings in MVP. Owner may mark a listing unavailable and may deactivate entire profile. | **BLOCKING SCOPE DECISION:** [Issue #33](https://github.com/BuildPro-Team/BuildPro/issues/33) requires CRUD and the API plan includes listing DELETE. Explicitly approve deferring DELETE and narrowing #33 to create/read/update plus profile activation/deactivation, or approve a withdrawal design that preserves Material's reference protection. `UNAVAILABLE` is not equivalent to a withdrawn/unpublished listing. |
| **S33-07** | Reuse approved API conventions, ADR-007 Web cookie/CSRF and Flutter Auth-owned Bearer, current paging and strong resource-bound ETag/`If-Match` pattern (with PostgreSQL `xmin` shadow concurrency metadata), deny-by-default resource authorization. | Review exact DTO/schema, validation, typed errors, SQL locking and OpenAPI; do not assume prior Material Catalog's ETags/headers can be blindly copied to new resources. |

**Decision ledger**

Record the product or team disposition, date and evidence link for each row. Record independent technical review separately.

| Decision | Product-owner/team decision | Independent technical/security/database review | Evidence link |
|---|---|---|---|
| S33-01 | PENDING FORMAL RECORD | PENDING | — |
| S33-02 | PENDING FORMAL RECORD | PENDING | — |
| S33-03 | PENDING FORMAL RECORD | PENDING | — |
| S33-04 | PENDING FORMAL RECORD | PENDING | — |
| S33-05 | PENDING D06 RECONCILIATION | PENDING | — |
| S33-06 | PENDING CRUD SCOPE DECISION | PENDING | — |
| S33-07 | PENDING CONTRACT REVIEW | PENDING | — |

## 2. Logical entities and ownership

- `Supplier`: `supplier_id` (UUID PK), `organization_id` (UUID FK, required, unique), `company_name` (required string), `status` (required enum).
- `SupplierMaterial`: `supplier_material_id` (UUID PK), `supplier_id` (UUID FK required), `material_id` (UUID FK required), `supplier_product_code` (nullable string), `availability_status` (nullable enum), `product_description` (nullable text).

No persisted `verifiedBy`, `published`, `price`, `stockQuantity`, `currency` or `unit` fields are authorized by this proposal. The server resolves `User → Organization → Supplier → SupplierMaterial` on every own-resource access. The Organization must have the approved `SUPPLIER` type, and all relevant actors and organizations must be currently eligible.

## 3. Proposed role and resource authorization matrix

`S` means **effective current SUPPLIER role AND active User AND active Supplier-type Organization**. `P` means **effective current PROCUREMENT_OFFICER role AND active User AND active `CONSTRUCTION_COMPANY` Organization**. Mixed roles are checked per operation and Organization type. `M/E/A-only` is not an automatic permission grant. The cross-tenant buyer discovery matrix is strictly **conditional on approving S33-05 against D06**.

| Operation | Eligible S in own supplier Org | S in another Org | Eligible buyer P | M / E / A-only |
|---|---|---|---|---|
| Create own Supplier profile if absent | Proposed allow | Deny | Deny | Deny |
| Read/update own companyName; activate/deactivate profile | Proposed allow | Deny | Deny | Deny |
| Read own listings and listing details | Proposed allow | Deny | Deny | Deny |
| Add/update own listings | Proposed allow **only while own Supplier profile ACTIVE** | Deny | Deny | Deny |
| Browse buyer-facing Supplier directory and authorized listing summaries | Deny by Supplier role alone | Deny | **Pending S33-05 approval** | Deny |
| Modify global `Material` or `MaterialCategory` | **Not granted by S** | Not granted | Governed **independently** by SEC-08 role P and existing policy | Governed independently by SEC-08 |

An account with S and P in a Supplier-type Organization is ineligible for buyer discovery through #33. [The current global Catalog policy](../../backend/src/BuildPro.Api/Materials/MaterialCatalogAuthorization.cs) separately grants write capability to P. Confirm whether the Supplier write restriction in #33 refers to the S capability alone. A change to global policy requires its own recorded decision.

Resource IDs in URLs and roles submitted in request bodies are never authorization. Listing lookup, counts, search, pagination, direct detail and mutation always scope before projection; return non-leaking denial / opaque `404` for hidden identifiers, consistent with existing API conventions.

## 4. Supplier lifecycle and invariants (proposed)

- `ABSENT → ACTIVE` via eligible `POST /suppliers/me` once. Concurrent creation is serialized by a DB uniqueness constraint and returns one success and a stable conflict for the other.
- `ACTIVE → INACTIVE` via a conditional deactivate command; `INACTIVE → ACTIVE` via a conditional activate command. No transition implies third-party verification. A command matching the current state returns `200` with the current ETag and no database write after checking the precondition.
- Inactive: own eligible S may read own profile/listings and rename profile/reactivate, but may not add/modify listings; no buyer discovery. This is *in addition* to active User/Organization/role checks.
- Listing `material_id` and `supplier_id` immutable. Optional code/description/availability mutable when active. No deletion or cross-supplier reassignment without S33-06 approval amendment.
- A SupplierMaterial row is a durable business reference to its global Material even when Supplier is inactive or availability is `UNAVAILABLE`/null.

## 5. Candidate validation rules (all subject to reviewer and team sign-off)

| Field | Candidate normalization and validation |
|---|---|
| `companyName` | required, nonblank after the proposed reuse of the Material Catalog boundary trim; ≤ 200 Unicode scalars; reject invalid Unicode, NUL and C0/C1 controls before trim |
| `supplierProductCode` | nullable; boundary trimmed, whitespace-only → null; ≤ 64 Unicode scalars; reject invalid Unicode, NUL and C0/C1 controls before trim; preserve display casing; case-insensitive DB uniqueness per Supplier after agreed normalization/collation |
| `productDescription` | nullable; boundary trimmed, whitespace-only → null; ≤ 2000 Unicode scalars; reject invalid Unicode, NUL and C0/C1 controls other than LF and Tab |
| `availabilityStatus` | `AVAILABLE`, `UNAVAILABLE` or JSON null; no user-provided extra case or value; absence on PATCH means unchanged |
| `materialId` | required existing global Material on creation; server confirms identity and creates FK under material reference-lock protocol; immutable afterward |
| Request body | strict JSON, allowlisted fields, reject duplicate/unknown fields, reject `supplierId`, `organizationId`, supplied `status` in generic PATCH; bounded size (proposed 16 KiB) |

Reuse the boundary whitespace set and Unicode scalar counting from the [Material Catalog contract](MATERIAL_CATALOG_DATABASE_CONTRACT.md#3-text-normalization-and-validation). Preserve display casing and use no NFC/NFKC normalization. PostgreSQL is authoritative for SKU uniqueness. Test its collation and `lower()` with null, blank, non-ASCII casing and concurrent inserts.

## 6. Proposed REST contract (not approved endpoints)

All routes use `/api/v1` and explicit camel-case JSON DTOs. All responses, including early failures, use `Cache-Control: no-store`. Only owner endpoints return the private projection.

| Endpoint | Purpose | Proposed outcome |
|---|---|---|
| `GET /suppliers/me` | own profile | `200` own DTO + strong ETag, `404` if profile absent |
| `POST /suppliers/me` | self-bootstrap with `{companyName}` | `201` own DTO + Location + ETag |
| `PATCH /suppliers/me` | update own `{companyName}` | `200` own DTO + new/current ETag with mandatory exact If-Match |
| `POST /suppliers/me/activate` | activate own profile with no body | `200` own DTO + ETag; mandatory If-Match |
| `POST /suppliers/me/deactivate` | deactivate own profile with no body | `200` own DTO + ETag; mandatory If-Match |
| `GET /suppliers/me/materials` | own listings | `200` scoped paginated own listings |
| `POST /suppliers/me/materials` | create with `{materialId, supplierProductCode?, availabilityStatus?, productDescription?}` | `201` own DTO + Location + ETag |
| `GET /suppliers/me/materials/{id}` | own listing detail | `200` own DTO + ETag |
| `PATCH /suppliers/me/materials/{id}` | update at least one of `supplierProductCode`, `availabilityStatus`, `productDescription` | `200` own DTO + ETag; mandatory If-Match |
| `GET /suppliers` | buyer-approved discovery | `200` scoped paginated buyer summaries **only if S33-05 approved** |
| `GET /suppliers/{id}` | authorized buyer details | `200` limited fields or opaque `404` **only if S33-05 approved** |
| `GET /suppliers/{id}/materials` | buyer-approved listings | `200` limited fields and scoped counts **only if S33-05 approved** |

The proposed response DTOs are:

- `OwnSupplier {supplierId, companyName, status}`.
- `OwnListing {supplierMaterialId, materialId, supplierProductCode, availabilityStatus, productDescription}`.
- `BuyerSupplier {supplierId, companyName}`.
- `BuyerListing {materialId, materialCategoryId, materialCategoryName, name, defaultUnit, availabilityStatus}`. No SKU/private productDescription disclosed in buyer projection until a separate approved decision.
- `Page<T> {data: T[], page: {number, size, totalItems, totalPages}}`; proposed defaults `page=1` and `pageSize=25`, with maxima of 10000 and 100 respectively.

Search uses a literal, case-insensitive substring of up to 200 Unicode scalars. The directory searches `companyName`. Both listing views search Material name. The owner can also search SKU. Filters `materialId`, `materialCategoryId` and `availabilityStatus` constrain one matching listing, including when filtering the directory. Order by normalized name, then UUID. Apply visibility before pagination, counts and projection. Read page and count from one repeatable-read snapshot. An omitted PATCH field leaves its value unchanged. Explicit null clears only nullable fields. Reject empty PATCH, unknown properties and duplicate keys.

### Concurrency and error taxonomy

The [current Material Catalog formatter](../../backend/src/BuildPro.Application/Materials/MaterialCatalogRevision.cs) uses a strong resource-specific hash. Its [header parser](../../backend/src/BuildPro.Api/Materials/MaterialCatalogHttp.cs) accepts only Material Catalog prefixes. S33-07 proposes a separate quoted `"sc-v1.<base64url SHA-256>"` token bound to resource kind, UUID, the owner representation and PostgreSQL `xmin`. The private listing DTO carries only the Material ID, so its revision does not depend on joined display labels. Confirm that both clients support the new token without changing existing Material Catalog parsers.

- Return the ETag on owner detail reads and successful writes. All owner PATCH and lifecycle commands require exactly one strong `If-Match`. Check resource scope before emitting a resource-specific precondition error.
- Use `401` for unauthenticated requests, `403` for an ineligible operation and the same `404` for hidden or absent resources. Use `400` for malformed input or an invalid, weak, wildcard or multi-value precondition. Use `428` if the required header is missing and `412` for a well-formed Supplier Catalog token that fails the target comparison. Use `409` for duplicate organization, material pair or SKU and incompatible profile state. Use `422` for semantic validation, including a nonexistent Material on create. Use `413`, `415` and `503` for size, media type and store unavailability.
- Agree stable feature codes and field allowlists before client integration. Return sanitized `ProblemDetails`. After an ambiguous write or a stale ETag, the client reads the resource before a user-directed retry.
- Reuse [ADR-007](../architecture/AUTHENTICATION_SESSION_CONTRACT.md#6-http-and-client-contract) and the [API conventions](../implementation/API_CONVENTIONS.md). Web uses trusted same-origin HTTPS with Cookie and CSRF. Flutter uses the Auth-owned Bearer over trusted HTTPS and OS-backed secure storage.

## 7. PostgreSQL schema, Material FK guard and locking (implementation design gate)

**Required logical constraints:** UUIDv7 IDs generated using existing conventions; `Supplier.organization_id` required unique FK to eligible Organization checked by backend; SupplierMaterial FK to Supplier and Material; FK deletions `RESTRICT`. Pending S33-03, proposed `UNIQUE(supplier_id, material_id)` and a partial per-supplier unique non-null normalized SKU index. Pending S33-02/04, CHECK constraints enforce exact profile/availability vocabularies. Add Material-FK lookup index. No extra user-visible revision columns.

**Material Reference Guard.** Ship the FK and detector in the same change. The [current detector](../../backend/src/BuildPro.Infrastructure/Materials/PostgresMaterialCatalogStore.cs#L357) rejects any inbound FK to Material. A new unrecognized FK causes semantic updates to fail closed with `503` even with an empty source table. Match each covered FK by its schema, table and key columns, and check only the target Material or Materials in the target category under the existing locks. A known reference produces the existing `409` conflict. Inactive profiles and unavailable listings still protect their Material references. Retain coverage for [unknown inbound FKs](../../backend/tests/BuildPro.IntegrationTests/Materials/MaterialCatalogApiTests.cs#L198).

**Concurrency review.** The [Material Catalog contract](MATERIAL_CATALOG_DATABASE_CONTRACT.md#4-safe-updates-and-reference-integrity) requires category before Material and `FOR KEY SHARE` on Material before inserting a reference. The [existing store](../../backend/src/BuildPro.Infrastructure/Materials/PostgresMaterialCatalogStore.cs#L272) takes `FOR UPDATE` for semantic updates. The proposed write order under `READ COMMITTED` is **Organization → User → Supplier → MaterialCategory → Material → SupplierMaterial**, with ascending UUIDs if a group has multiple rows.

- Lock Organization and User with `FOR SHARE` and re-read current eligibility and roles. Lock Supplier with `FOR SHARE` for listing writes or `FOR UPDATE` for profile changes. A unique Organization key arbitrates concurrent creation when no Supplier row exists.
- On listing creation, take `FOR KEY SHARE` on the current MaterialCategory, then on Material. Recheck that the Material is still in the locked category. If it moved while waiting, abandon the attempt before writing and reacquire locks in a fresh transaction in the same order. For listing metadata PATCH, take `FOR UPDATE` on the scoped listing before checking the revision and writing.
- Test both outcomes of first listing creation racing a Material update or category rename. If the reference commits first, the later semantic change fails with a reference conflict. If the semantic change commits first, listing creation reads current state under lock. Test profile deactivation against listing writes and eligibility changes under the [ADR-007 in-flight semantics](../architecture/AUTHENTICATION_SESSION_CONTRACT.md#5-revocation-and-concurrency-contract). Session locks remain in ADR-007.

**Migration safety:** additive and independently reviewed migration, designer and model snapshot. Check latest migration at implementation time; prove fresh apply, upgrade retaining current Identity/Auth/Project/Material data, model parity and safe rollback/application version compatibility. The old binary may fail closed on the new FK, so coordinate schema/application deployment. Update the explicit [isolated fixture reset inventory](../../backend/tests/BuildPro.IntegrationTests/Identity/PostgresFixture.cs#L51) without broad `TRUNCATE ... CASCADE` or touching the existing `buildpro_dev`/unowned DB.

## 8. React and Flutter UI acceptance

- Supplier self-bootstrap only when eligible and absent; display the profile state, let eligible owners read their inactive catalog, and enable creates and edits only while active.
- Buyer discovery (if approved S33-05) as a separate buyer-facing projection and navigation. Keep private fields in the `/me` view.
- Loading, empty, inaccessible, validation, corrected-search, retry and ETag conflict recovery states; current role/source-of-truth validation on each sensitive action, never role hiding as security enforcement.
- Search/filter/page request cancellation, latest-request ownership, logout/account-switch stale-response discard, no cross-account retained catalog data.
- Trusted HTTPS browser and Android-real-server tests on synthetic data; responsive, accessible keyboard/focus/label states, and no secret leakage in logs or screenshots.

## 9. Mandatory test evidence before merge

1. Cross-org supplier A vs B unauthorized access for own/private list/detail/search/count/metadata and spoofed IDs/roles.
2. Anonymous, revoked session, inactive User/Organization, wrong Organization type, A-only role and mixed-role scenarios.
3. Profile create race (one profile per Org); duplicate Material listing and SKU normalization/null/Unicode races after S33-03 decision.
4. Profile `ACTIVE/INACTIVE` and no buyer-discovery leakage; no privilege escalation from availability or RFQ/Project identifiers.
5. Referenced Material updates and category renames return `409`, unreferenced updates succeed, and unknown FKs still return `503`. Exercise both commit orders for the first listing versus Material or category mutation, including a category move during lock acquisition.
6. Validate stale, missing, wrong-resource and malformed `If-Match`, concurrent edits, opaque `404` responses for foreign IDs regardless of token state, CSRF denial, Unicode/NUL and extra fields. Verify sanitized ProblemDetails and equivalent outcomes on Web and Flutter.
7. .NET build/unit/API/PostgreSQL 18 tests; EF fresh/upgrade/parity; React check/browser/live HTTPS; Flutter analyze/unit/widget/real Android HTTPS E2E on exact PR head. Record PASS/FAIL/BLOCKED/NOT RUN honestly.
8. Independent non-author review per `docs/ai/DEVELOPMENT_WORKFLOW.md`, current-head applicable CI and a human-only merge; no claims of GitHub protection or review approval without evidence.

## 10. Implementation phases (after GO)

0. Record product and team decisions for S33-01 through S33-07, including cross-organization policy and Issue #33 CRUD scope. Obtain independent technical/security/database review and clear Issue #31 QA sequencing gate.
1. Domain/Application API contract and unit tests on feature-owned branch/worktree.
2. Additive EF/PostgreSQL migration **together with** Material reference detector, lock/race tests and fixture updates; no unreviewed FK-only migration.
3. REST/OpenAPI implementations and negative authorization tests.
4. React supplier and buyer UX using Auth-owned transport; tests.
5. Flutter supplier and buyer UX using Auth-owned transport; native HTTPS tests.
6. Document acceptance/Knowledge Pack, independent human review, exact-head CI and human merge if permitted by reviewed governance policy.

**Design review: GO. Implementation: NO-GO.** [#33](https://github.com/BuildPro-Team/BuildPro/issues/33) is open with no recorded decision comments. [#31](https://github.com/BuildPro-Team/BuildPro/issues/31#issuecomment-6952068405) is open and awaits human disposition of Catalog QA and the historical review exceptions. [#32](https://github.com/BuildPro-Team/BuildPro/issues/32#issuecomment-6949145217) is open as a merge-governance item. Before merging, #33 requires GitHub `APPROVED` from a non-author and applicable successful CI on the PR head. Follow the [review workflow](../ai/DEVELOPMENT_WORKFLOW.md#review-evidence-reviewer-rotation-and-constrained-github-plans-issue-32) for recorded enforcement limitations.
