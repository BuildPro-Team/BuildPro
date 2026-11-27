# BuildPro — Supplier Catalog Contract (Issue #33)

> **STATUS: PRODUCT DIRECTION APPROVED — IMPLEMENTED ON FEATURE BRANCHES — PUBLISHED AS DRAFTS, NOT MERGED**
>
> **Owner:** [alaa452](https://github.com/alaa452) · **Independent reviewer:** [Ahmad501-ai](https://github.com/Ahmad501-ai)
>
> **Issue:** [#33](https://github.com/BuildPro-Team/BuildPro/issues/33) · **Reviewed main:** `7f70c1fdf3cef773e06ad019d7f144297a47df45` · **Decision reviewed at:** `a7f8ca9f075c49d711f2f49046c6ffb0ec317533`

## 0. Authority, scope and gates

The [authority index](../ai/SOURCE_OF_TRUTH.md) governs this contract. The [scope baseline](../requirements/SCOPE_BASELINE.md) includes Supplier Store and Catalog. The [ERD](ERD.puml) and [Data Dictionary](DATA_DICTIONARY.md#11-supplier) define the logical fields and relationships. The [EF model on Draft PR #55](../../backend/src/BuildPro.Infrastructure/Persistence/BuildProDbContext.cs) includes both entities. See the [API plan](../architecture/API_CONTRACT_PLAN.md#43-materials-and-supplier-catalog) and [delivery record](../implementation/SUPPLIER_CATALOG_DELIVERY.md) for the implementation heads, evidence, and unresolved gates.

- [D06](DECISIONS.md#d06--supplier-resource-access), [SEC-08](../architecture/SECURITY_AND_AUTHORIZATION.md#431-sec-08--global-shared-material-catalog), and [ADR-007](../architecture/AUTHENTICATION_SESSION_CONTRACT.md) retain their approved authority. SEC-08 covers the global `MaterialCategory` and `Material` catalog. The approved product scope covers organization-owned profiles and listings and limited buyer discovery under S33-05.
- Listings reference existing global Materials and carry supplier metadata. Prices, stock quantities, currencies, unit overrides, brand entities, and procurement operations are outside this scope.
- The recorded product decisions define scope; they are not technical approval or a historical pre-implementation sign-off. [Issue #31](https://github.com/BuildPro-Team/BuildPro/issues/31) is closed for the earlier Material Catalog QA slice; its automated-only MVP acceptance and post-merge human review do not approve Supplier Catalog. Independent technical, security and database review remains pending; [Issue #32](https://github.com/BuildPro-Team/BuildPro/issues/32) tracks separate merge governance.

## 1. Product-owner decision record (S33-01 — S33-07)

The project owner explicitly approved the MVP product direction on **2026-11-18** against [PR #53](https://github.com/BuildPro-Team/BuildPro/pull/53) at `a7f8ca9f075c49d711f2f49046c6ffb0ec317533`. The approval and scope amendment are recorded in [Issue #33](https://github.com/BuildPro-Team/BuildPro/issues/33). Independent human technical, security and database review remains pending.

| Decision | Approved product requirement or direction | Technical disposition |
|---|---|---|
| **S33-01** | Any eligible Supplier user may create and manage their organization's single profile. `companyName` is an independently editable, supplier-provided display name. | Server-derived ownership and bootstrap race locally verified. |
| **S33-02** | Start `ACTIVE`. Eligible owners may deactivate and reactivate the profile. Reactivation restores retained listings with their saved availability. The state represents catalog lifecycle only. | Lifecycle, retention and visibility locally verified. |
| **S33-03** | One listing per Supplier/Material. A supplied SKU is optional and unique within the Supplier. | PostgreSQL comparison, indexes and collision handling implemented and locally verified. |
| **S33-04** | `AVAILABLE`, `UNAVAILABLE` and JSON null are informational. Eligible buyers may see all three when the Supplier is active. `UNSPECIFIED` filters the null state. | Backend query and serialization implemented and locally verified; client evidence is recorded separately. |
| **S33-05** | Eligible Procurement Officers in active construction companies may discover active Suppliers before RFQ using the limited buyer projection. Manager-only directory, detail and listing access are excluded. Existing SEC-08 authority is preserved. | Backend scope and negative authorization locally verified, including F55-01. |
| **S33-06** | Defer profile and listing DELETE. Retain Material references through deactivation and all availability states. The owner accepts the lasting CAT-10 impact on Material fields and category names. | No DELETE route; standalone guard locally verified. Combined guard and rollout have rehearsal evidence only. |
| **S33-07** | Approve the REST and concurrency direction, including same-target conditional PATCH and parent revisions for lifecycle commands under ADR-007. | The branch implements ETags, `xmin`, locks, bounded retry and OpenAPI. See the delivery matrix for what was exercised and what still requires review. |

## 2. Logical entities and ownership

- `Supplier` has UUID PK `supplier_id`, required unique Organization FK `organization_id`, required string `company_name`, and required enum `status`.
- `SupplierMaterial` has UUID PK `supplier_material_id`, required FKs `supplier_id` and `material_id`, nullable string `supplier_product_code`, nullable enum `availability_status`, and nullable text `product_description`.

The server resolves User → Organization → Supplier → SupplierMaterial. A UUID in a URL never grants access. The mappings retain the approved logical fields. Verification, publication, prices, stock and unit overrides are outside this slice.

## 3. Product-approved role and resource authorization

`S` is a current effective `SUPPLIER` role and `P` is a current effective `PROCUREMENT_OFFICER` role. Each row assumes active User, active named Organization and valid session. Reload current eligibility on protected requests and recheck sensitive writes in their transaction. Missing, expired and revoked sessions follow ADR-007. An authenticated but operation-ineligible actor receives `403` before resource lookup. Look up owner targets through the owning Supplier only.

| Current roles | Organization type | Own Supplier management | Buyer directory, detail, and listings | Existing global Catalog write under SEC-08 |
|---|---|---|---|---|
| S | Supplier | Allow for own profile and listings per §4 | Deny | Deny |
| P | Supplier | Deny | Deny | Allow under existing P policy |
| S + P | Supplier | Allow for own profile and listings per §4 | Deny | Allow through existing P policy |
| S | Construction Company | Deny | Deny | Deny |
| P or S + P | Construction Company | Deny | Allow within the S33-05 discovery scope | Allow under existing P policy |
| Manager-only, Site Engineer-only, or System Administrator-only | Any eligible context | Deny | Deny | Deny |

Organization-less Administrator status grants no Supplier Catalog access. The Supplier role confers no global write capability. Issue #33's restriction applies to the S capability. Authority already conferred by P remains governed by SEC-08. The [current API policy](../../backend/src/BuildPro.Api/Materials/MaterialCatalogAuthorization.cs) and [persistence check](../../backend/src/BuildPro.Infrastructure/Materials/PostgresMaterialCatalogStore.cs#L414) require P and do not add an Organization-type restriction for an eligible organization-bound account.

### S33-05 limited cross-organization discovery

The product-approved exception is recorded under [TB-03](../architecture/SECURITY_AND_AUTHORIZATION.md#2-security-boundaries-and-enforcement-points) and [ID-10](DATABASE_RULES_AND_CONSTRAINTS.md#4-organization-accounts-roles-and-project-membership). The three buyer GET routes in §6 are limited to active Procurement Officers in active Construction Company organizations. Only active Supplier profiles in active Supplier-type organizations and the approved buyer projection are eligible, including scoped search, filters, counts and pages. Manager-only accounts receive no grant.

[D06](DECISIONS.md#d06--supplier-resource-access) governs Projects and membership, RFQs and bidding, quotations and competitor data, POs, deliveries, conversations and messages under their existing resource checks. The catalog exception is confined to buyer discovery and excludes Supplier management fields. Deployment of these routes requires the independent review and implementation gates in §10.

Apply buyer and target predicates before direct lookup, filtering, paging, counting or projecting. An eligible buyer receives identical `404` responses for absent and concealed detail or listing parents. A visible Supplier with no matching listings yields an empty page. Evaluate the current role, both Organization predicates and profile state on the authoritative primary in the same read snapshot as the scoped rows and counts. Requests whose authorization read starts after committed revocation or deactivation must observe the change. Previously authorized in-flight reads follow ADR-007 semantics. No positive authorization cache or cross-account client retention.

## 4. Supplier lifecycle and retention

- An eligible S can bootstrap `ABSENT → ACTIVE` once with `POST /suppliers/me`. The API derives User and Organization and generates the Supplier ID. Uniqueness on the Organization FK arbitrates concurrent creation. One attempt returns `201` and the other returns the stable profile conflict in §6.
- Any eligible S in the owning Organization can read, rename, activate or deactivate its profile. Both clients identify `companyName` as supplier-provided. `ACTIVE` controls catalog visibility and editing and confers no business verification, credit approval, badge, or procurement access.
- Owners can read an inactive profile and its listings. Listing create/PATCH requires an active profile. Reactivation restores retained listings to the approved buyer projection according to saved availability. A command for the current state succeeds with the same revision only after the current parent revision matches. It makes no profile write.
- The Supplier and Material associations are immutable. `UNAVAILABLE` is visible availability information and does not hide, unpublish, delete or withdraw a listing. Deactivation affects the entire profile. A retained listing remains a durable Material reference in every availability/profile state.
- **S33-06 narrows the [Issue #33 scope](https://github.com/BuildPro-Team/BuildPro/issues/33) to create, read and update plus profile activation and deactivation.** Physical DELETE for profiles and listings is deferred. A future individually withdrawn listing would require separate approval of visibility, owner access, transitions and reference retention.

## 5. Validation and uniqueness

Validate Unicode and apply the field's control-character rule before trimming. The implementation uses the [Material Catalog boundary whitespace set and scalar counting](MATERIAL_CATALOG_DATABASE_CONTRACT.md#3-text-normalization-and-validation). Preserve internal whitespace and display casing. The server owns validation and PostgreSQL owns uniqueness.

| Field | Implemented validation and normalization |
|---|---|
| `companyName` | Required on bootstrap and profile PATCH. Trim, reject blank, and require ≤ 200 Unicode scalars. Reject invalid Unicode, NUL and C0/C1 controls before trimming. |
| `supplierProductCode` | Nullable. Reject invalid Unicode, NUL and C0/C1 controls, including tabs or LF even if the entire input is whitespace. Trim permitted boundary whitespace, convert empty to null, and require ≤ 64 Unicode scalars for a non-null value. |
| `productDescription` | Nullable. Reject invalid Unicode, NUL and C0/C1 controls except LF and tab. Trim boundary whitespace, convert empty to null, and require ≤ 2000 Unicode scalars for a non-null value. |
| `availabilityStatus` | Exact `AVAILABLE`, `UNAVAILABLE`, or JSON null. Omitted on create defaults to null. Omitted on PATCH preserves the value. Explicit null clears it. Null means unspecified availability and implies no draft state, quotation or inventory guarantee. |
| `materialId` | Nonzero UUID of an existing global Material. Required on listing creation and forbidden on PATCH. Confirm under the Material reference locks. |
| Body | Strict UTF-8 JSON object, 16 KiB bound, exact allowlisted fields. Reject duplicate or unknown keys and all client-supplied `organizationId`, `supplierId`, `actorId`, `roles`, and generic `status` mutations. Reject empty PATCH. Omitted optional fields preserve state on PATCH. Explicit null clears nullable fields only. |

**F55-02 — implemented media-type hardening; pending independent technical review:** Supplier writes accept `application/json` without a charset or with one case-insensitive `charset=utf-8`, including valid quoted strings and quoted-pairs. Other JSON subtypes, bare, malformed or repeated charset parameters (even identical), and invalid whitespace around the media-type slash or parameter equals sign return `415 SUPPLIER_UNSUPPORTED_MEDIA_TYPE`. This is a proposed ambiguity-prevention rule, not a change to the strict UTF-8 body contract or error precedence. React and Flutter send `application/json` without a charset. [RFC 9110 parameter syntax](https://www.rfc-editor.org/rfc/rfc9110.html#section-5.6.6) · [RFC 8259 JSON encoding](https://www.rfc-editor.org/rfc/rfc8259.html#section-8.1)

The PostgreSQL implementation of S33-03 uses `UNIQUE (supplier_id, material_id)` and a partial unique B-tree key `(supplier_id, lower(supplier_product_code COLLATE pg_catalog.pg_unicode_fast)) WHERE supplier_product_code IS NOT NULL`. Store only trimmed, nonempty non-null SKUs and enforce that storage invariant, length and allowed characters in PostgreSQL. Use the explicit trim set in DB checks. Null SKUs have no index entry. On PostgreSQL 18 UTF-8 this collation gives Unicode lowercase mapping and deterministic code-point comparison. Equality means equal lowercase keys. Apply no NFC/NFKC, accent folding, culture-specific casing or alternate client comparison. For example, `É-1` and `é-1` collide, and composed `é` and decomposed `e + U+0301` stay distinct. Recheck comparison and collisions on a PostgreSQL major upgrade. [PostgreSQL 18 collations](https://www.postgresql.org/docs/18/collation.html#COLLATION-MANAGING-STANDARD)

Serialize listing writers within a Supplier as in §7. Under the Supplier lock, check duplicate Material pair first, then non-null SKU using the index expression, excluding the current listing on PATCH. When both keys collide, return `SUPPLIER_MATERIAL_EXISTS`. A SKU-only collision returns `SUPPLIER_SKU_EXISTS`. Keep both unique indexes as the database backstop and map named violations to their stable sanitized `409` responses. CAT-04 records the product uniqueness rule. Local PostgreSQL 18 tests exist; the expression, collation, constraints and index rollout still require independent review. [CAT-04](DATABASE_RULES_AND_CONSTRAINTS.md#5-projects-tasks-materials-and-supplier-catalog)

## 6. REST implementation — technical review pending

All routes use `/api/v1`, explicit camel-case DTOs and `Cache-Control: no-store`, including early failures. Enforce ADR-007 and [API conventions](../implementation/API_CONVENTIONS.md). Classify the interactive routes below as foreground session activity server-side. Background polling must not use them as keepalive.

| Endpoint | Request | Implemented success |
|---|---|---|
| `GET /suppliers/me` | Eligible owner | `200` OwnSupplier + ETag |
| `POST /suppliers/me` | Eligible owner, `{companyName}` | `201` OwnSupplier + ETag and Location `/api/v1/suppliers/me` |
| `PATCH /suppliers/me` | `{companyName}` + exact profile `If-Match` | `200` OwnSupplier + ETag |
| `POST /suppliers/me/activate` | `{expectedSupplierRevision}` | `200` OwnSupplier + parent ETag |
| `POST /suppliers/me/deactivate` | `{expectedSupplierRevision}` | `200` OwnSupplier + parent ETag |
| `GET /suppliers/me/materials` | Eligible owner, listing query | `200` Page<OwnListing> |
| `POST /suppliers/me/materials` | `{materialId, supplierProductCode?, availabilityStatus?, productDescription?}` | `201` OwnListing + ETag and Location `/api/v1/suppliers/me/materials/{id}` |
| `GET /suppliers/me/materials/{id}` | Eligible owner, listing UUID | `200` OwnListing + ETag |
| `PATCH /suppliers/me/materials/{id}` | At least one of `supplierProductCode`, `availabilityStatus`, `productDescription` + exact listing `If-Match` | `200` OwnListing + ETag |
| `GET /suppliers` | Eligible buyer, directory query, scoped by S33-05 | `200` Page<BuyerSupplier> |
| `GET /suppliers/{id}` | Eligible buyer, visible Supplier UUID, scoped by S33-05 | `200` BuyerSupplier |
| `GET /suppliers/{id}/materials` | Eligible buyer, visible Supplier UUID and listing query, scoped by S33-05 | `200` Page<BuyerListing> |

- `OwnSupplier {supplierId, companyName, status}`
- `OwnListing {supplierMaterialId, materialId, supplierProductCode, availabilityStatus, productDescription}`
- `BuyerSupplier {supplierId, companyName}`
- `BuyerListing {materialId, materialCategoryId, materialCategoryName, name, defaultUnit, availabilityStatus}`. The buyer projection excludes SKU, private description, Organization and user IDs, and owner revisions.
- `Page<T> {data: T[], page: {number, size, totalItems, totalPages}}`. `page` and `pageSize` are integers with defaults 1 and 25, allowed ranges 1–10000 and 1–100. An empty authorized page has an empty array and zero pages when the total is zero.

`search` is an optional literal case-insensitive substring up to 200 Unicode scalars. Trim the boundary set, treat blank as omitted, reject invalid Unicode/NUL/control characters, and parameterize/escape SQL pattern metacharacters. Compare a literal substring using PostgreSQL `lower` with `pg_catalog.pg_unicode_fast` on the search term and field. Search `companyName` in the directory, Material name in listing views, and SKU only in owner listings. Order by lowercased company/Material name respectively using `pg_catalog.pg_unicode_fast`, then Supplier or listing UUID. Count and page from the same authorized repeatable-read snapshot.

`materialId` and `materialCategoryId` accept nonzero UUIDs. Omit `availabilityStatus` to include all states, or pass exactly `AVAILABLE`, `UNAVAILABLE`, or `UNSPECIFIED`. `UNSPECIFIED` selects SQL `IS NULL` and is a query token only. Empty, `null` as text, other values, and repeated or unknown query parameters return `400`. Directory listing filters must all match the same visible listing. Directory counts count suppliers once. A directory query with no listing filters can include active profiles with zero listings.

### Revisions and lifecycle commands

A Supplier revision is `sc-v1.` followed by 43 base64url characters encoding an unpadded SHA-256 digest. Bind a deterministic versioned encoding of resource kind, resource UUID, owner DTO and unsigned PostgreSQL `xmin`. Surround the opaque revision with double quotes at the HTTP ETag boundary. The owner listing DTO carries Material ID and no joined display labels. Return revisions on owner detail, POST creation, successful PATCH and lifecycle commands. Owner lists have no item validator. Fetch detail before editing.

PATCH uses exactly one strong `If-Match` obtained from the same resource URI. A syntactically valid token for a different Supplier resource returns `412` on a visible eligible target. Missing header returns `428`. Reject weak, wildcard, multi-value, malformed or other module prefixes with `400`. A current revision plus a normalized no-op returns `200` and the same token. Compare under the write lock before treating a request as a no-op.

The lifecycle POSTs use the [Project command precedent](../architecture/PROJECT_MANAGEMENT_API_CONTRACT.md#operations). They take the unquoted parent revision as `expectedSupplierRevision` from `GET /suppliers/me`, because the profile is the conditional resource while the POST targets an action URI. These commands do not interpret `If-Match` as a parent revision. For a visible eligible target, reject such a supplied header with `400`. Missing or invalid revision field is `422`. A well-formed stale or wrong-resource parent revision is `409`, even when the requested state is already current. Return the resulting profile and parent ETag with `Content-Location: /api/v1/suppliers/me`. [RFC 9110 If-Match and precondition evaluation](https://www.rfc-editor.org/rfc/rfc9110.html#section-13.1.1)

### Error precedence and representation

Use sanitized `ProblemDetails` with `code`, `requestId` and allowlisted field errors when relevant. Keep ADR-007 codes. Expose neither submitted sensitive values nor database diagnostics. Evaluate business stages in the order below. A required-store failure returns `503` at the stage where it prevents a decision.

| Stage | Failure and precedence |
|---|---|
| 1. Existing auth boundary | Preserve ADR-007 transport and CSRF behavior, including `400 AUTH_TRANSPORT_CONFLICT` and `400 AUTH_CSRF_INVALID` when those guards reject. Missing, expired or revoked authentication on the protected operation is `401 AUTH_REQUIRED`. A required auth-store outage is `503 AUTH_UNAVAILABLE`. Run these boundaries before Supplier validation and resource lookup. |
| 2. Operation eligibility | Current role/Organization context or discovery-policy denial returns `403 ACCESS_DENIED` before inspecting IDs or request fields. Recheck current eligibility under the write locks before resource-specific decisions. |
| 3. Transport bounds and request shape | Body over 16 KiB gives `413 SUPPLIER_PAYLOAD_TOO_LARGE` before media type validation, then unsupported media type gives `415 SUPPLIER_UNSUPPORTED_MEDIA_TYPE`. Malformed path UUID, query, JSON/object shape, empty PATCH, duplicate/unknown fields, or wrong scalar types give `400 SUPPLIER_INVALID_REQUEST`. The command revision field is an exception. Validate its presence, type and format and evaluate PATCH headers after scope and state. |
| 4. Scoped resource and current state | Return the same `404 RESOURCE_NOT_FOUND` for missing/concealed owner listing or buyer target and for operations requiring an absent own profile. This takes precedence over every revision outcome. An inactive owning profile blocks listing writes with `409 SUPPLIER_INACTIVE`, even with a stale or missing revision. |
| 5. Preconditions | For otherwise eligible PATCH, `428 SUPPLIER_PRECONDITION_REQUIRED` for missing header, `400 SUPPLIER_INVALID_REQUEST` for invalid header, then `412 SUPPLIER_VERSION_CONFLICT` for a well-formed mismatch. For lifecycle commands, use the explicit parent-revision outcomes above with `SUPPLIER_VALIDATION_FAILED` or `SUPPLIER_VERSION_CONFLICT`. |
| 6. Business input and duplicates | `422 SUPPLIER_VALIDATION_FAILED` for semantically invalid fields, missing required business values, or a nonexistent Material on create. On valid input check duplicates. Return `409 SUPPLIER_PROFILE_EXISTS`, `SUPPLIER_MATERIAL_EXISTS`, or `SUPPLIER_SKU_EXISTS` with the precedence in §5. |
| 7. Transaction outcome | Commit or return `503 SUPPLIER_UNAVAILABLE` on store unavailability or exhausted safe transaction retries. Use existing sanitized handling for unexpected failures. |

## 7. PostgreSQL schema, Material reference guard and locking

[Supplier mappings](../../backend/src/BuildPro.Infrastructure/Persistence/Suppliers/SupplierConfigurations.cs) and [migration `20261119140000_AddSupplierCatalog`](../../backend/src/BuildPro.Infrastructure/Persistence/Migrations/20261119140000_AddSupplierCatalog.cs) implement the logical ERD with UUIDv7 IDs generated by the domain, restrictive Organization/Supplier/Material FKs, a unique Organization FK, a Material lookup index, and CHECK constraints for IDs, text, profile status and nullable availability. The transaction rechecks Organization type. EF maps PostgreSQL `xmin` as shadow concurrency metadata on both tables; it is not a logical ERD field. Physical details are implemented on #55 but not independently approved.

### Material reference guard and deployment

A first retained SupplierMaterial can permanently prevent semantic updates to a global Material and renaming its category. This follows the [approved safe-update rules](MATERIAL_CATALOG_DATABASE_CONTRACT.md#4-safe-updates-and-reference-integrity). The project owner explicitly accepted that an eligible Supplier can establish this durable reference and that protection persists while a listing is unavailable or its profile is inactive. Any future listing lifecycle must preserve the approved reference rules.

On #55, the [standalone detector](../../backend/src/BuildPro.Infrastructure/Materials/PostgresMaterialCatalogStore.cs#L357) recognizes the restrictive `public.supplier_materials(material_id) → public.materials(material_id)` relationship by schemas, tables, column lists and delete action. It does not recognize the #34 FK. Unknown inbound coverage returns a sanitized `503`, even when the unknown table has no references. The [combined Phase 4A guard](../implementation/SUPPLIER_CATALOG_DELIVERY.md#database-integration-handoff) recognizes both exact named FKs, checks structural and enforcement flags, and fails closed on malformed or missing expected constraints. That combined guard is rehearsal evidence only, not delivered runtime behavior.

Under the existing semantic update locks, query the recognized references for the target Material or the Materials in the category being renamed. Keep the existing `409` for a prohibited semantic change, preserve no-op behavior, and allow edits to unreferenced targets with known coverage. Prove recognition with an empty SupplierMaterial table, a different Material in the same category, an unrelated category, retained inactive/unavailable listings, and unknown FK coverage. The same-category reference blocks the category rename while leaving an unreferenced Material eligible for its own update.

Verify fresh migration, upgrade with Identity/Auth/Project/Material data intact, snapshot/model parity, explicit isolated fixture inventory, and deployment version compatibility. Coordinate schema and compatible application rollout so an old detector never serves semantic writes against the new FK. Rehearse holding those writes during cutover if needed. After SupplierMaterial data exists, use compatible application rollback or a forward fix that retains the data. No destructive Down rollback or startup migration. [Fixture reset](../../backend/tests/BuildPro.IntegrationTests/Identity/PostgresFixture.cs#L51)

### Write transactions and expected races

Use short `READ COMMITTED` transactions with Organization → User → Supplier → MaterialCategory → Material → SupplierMaterial ordering. Acquire peer locks in consistent ascending UUID order and take the final mode on the first acquisition. Preserve the approved category-before-Material order and [ADR-007 identity lock and revocation rules](../architecture/AUTHENTICATION_SESSION_CONTRACT.md#5-revocation-and-concurrency-contract). Leave session locking to ADR-007. No Supplier path acquires an identity lock after a catalog lock.

- Take Organization and User `FOR SHARE` and re-read current ownership, status, type and roles after locking. Profile mutations take Supplier `FOR UPDATE`. Listing writers take Supplier `FOR NO KEY UPDATE` to serialize duplicate probes and conflict with status changes. Re-read the profile after acquisition in a fresh statement. Metadata PATCH takes the scoped SupplierMaterial `FOR UPDATE` before checking its revision and updating. No Material or category lock is needed for metadata-only PATCH.
- For listing create, use a preliminary category ID only as a lock hint. Take category `FOR KEY SHARE`, then Material `FOR KEY SHARE`. Re-read the Material and its category after both locks. If reassigned while waiting, roll back before acquiring any different category lock and start fresh. The existing semantic update path keeps `FOR UPDATE` on category and Material. Query references in a fresh statement after those locks to see commits that occurred during waits. [PostgreSQL 18 row locks](https://www.postgresql.org/docs/18/explicit-locking.html#LOCKING-ROWS) · [READ COMMITTED](https://www.postgresql.org/docs/18/transaction-iso.html#XACT-READ-COMMITTED)
- If the first listing commits first, an otherwise valid semantic edit or category rename returns the existing reference `409`. If the semantic change commits first, a listing create uses the latest Material by ID under lock, including after a reassignment restart. If deactivation commits first, a waiting create/PATCH returns `409 SUPPLIER_INACTIVE`. If a listing write commits first, deactivation hides the retained result. Compare the profile revision for activation/deactivation and the listing revision for listing PATCH while locked. Two different writes with the same revision cannot both update the same row.
- Roll back the whole transaction on failure. Allow at most three total attempts for a pre-write category move or PostgreSQL-confirmed whole-transaction abort (`40P01` or `40001`). Use a fresh transaction and recheck eligibility, scope, deadlines, precondition and uniqueness on each attempt. Honor cancellation. When the retry budget is exhausted, return the sanitized `503`. Do not replay an ambiguous commit, a domain/precondition conflict, or arbitrary storage errors. Preserve ADR-007's distinction between a newly revoked request and one already in flight.

The branch implements this lock order and retry policy. The [delivery matrix](../implementation/SUPPLIER_CATALOG_DELIVERY.md#requirement-to-evidence-matrix) separates verified race cases from final acceptance gaps.

## 8. React and Flutter acceptance

- Use existing Auth-owned Web HTTPS cookie/CSRF and Flutter trusted-HTTPS bearer with OS-backed secure storage. Reuse the existing logout/session-generation cancellation rules, all-response no-store, and auth response handling. A resource denial or transient outage does not clear valid credentials.
- Parse Supplier ETags separately from existing Material Catalog formats. For PATCH send the exact quoted value from detail or write, and for lifecycle commands send the unquoted parent revision. Fail closed on absent/invalid validators, refresh after version conflicts or an ambiguous write, and require a deliberate user retry. Keep edited field values for correction and avoid stale or automatic write replay.
- Match server Unicode-scalar and control checks, literal search and the three-value availability filter. Render supplier-provided names and descriptions as text. Show distinct loading, empty, inaccessible, validation, inactive, conflict and retry states. Accessible labels, focus and responsive layouts apply to both roles.
- Keep owner and buyer projections and navigation distinct. Owner lists can resolve Material display labels through the existing authorized global catalog. Cancel superseded search/filter/page requests and discard stale account/session responses after logout or account switch. Show eligibility hints while enforcing all decisions on the server.

## 9. Required acceptance evidence before implementation merge

| Finding / decision | Required acceptance evidence |
|---|---|
| S33-01 bootstrap | Multi-user same-org race yields one `201` and one profile `409`. Wrong-org ownership or spoofed identifiers cannot create or modify a profile. Name remains supplier-provided. |
| S33-02 activation | Initial active state, conditional transitions, stale no-ops, inactive owner reads, no inactive writes/discovery, and reactivation with saved availability. No verification presentation or wider access. |
| S33-03 uniqueness | Concurrent creates for the same Material or SKU give one winner. Concurrent PATCHes to the same SKU on different listings give one winner. Pair-before-SKU precedence, multiple nulls, allowed blanks, forbidden tabs/NUL, distinct suppliers, non-ASCII case and composed/decomposed comparisons match §5 in PostgreSQL 18. |
| S33-04 availability | All three states appear for a visible active Supplier without a filter. `UNSPECIFIED` selects only null. Test omitted/null PATCH, invalid filter, same-listing directory predicates and consistent counts. |
| S33-05 cross-org discovery | Verify the recorded catalog-only grant. Eligible buyers see only approved fields of visible Suppliers. Assert absent/concealed parity and no indirect disclosure via search, filters, counts or pagination. Prove zero Project, transaction or conversation authority conferred. |
| S33-05 Manager detail | Manager-only directory, detail and listings denied. Test all three routes independently. |
| S33-05 mixed roles | Exercise every role/Organization row, unrelated Supplier IDs, admin-only, inactive User/Organization, unauthenticated and revoked sessions. Assert unchanged SEC-08 P authorization. |
| S33-06 deletion | Scope amendment evidence. No DELETE or individual hide via `UNAVAILABLE`. Deactivated and unavailable rows retain Material protection. |
| S33-07 Material FK guard | Owner acknowledgment and same-change FK, detector, coverage, migration and rollout evidence. Known empty FK/unreferenced edits succeed, retained references return `409`, and unknown FK causes `503` independently of known references. |
| S33-07 locking | Both commit orders for first listing vs Material edit/category rename/move and deactivation vs listing write. Role/Organization changes, bounded known-abort retry, whole-transaction rollback and deadlines have PostgreSQL 18 evidence. |
| S33-07 HTTP and clients | Cover all error precedence stages, including foreign/missing target with missing/malformed/stale tokens, wrong-resource tokens, no-ops, simultaneous revisions, CSRF, early no-store and stable ProblemDetails. Assert React/Flutter handling over real trusted HTTPS and regression coverage for existing Material Catalog ETags and auth. |

Run .NET build/unit/API/PostgreSQL 18 tests, EF fresh/upgrade/parity, React lint/unit/browser/live HTTPS, and Flutter analyze/widget/real Android HTTPS on the implementation head. Record executed outcomes and skipped or unrun checks separately. Preserve [independent non-author review and human-only merge](../ai/DEVELOPMENT_WORKFLOW.md#review-evidence-reviewer-rotation-and-constrained-github-plans-issue-32), recorded GitHub `APPROVED` review per Issue #33, and applicable successful CI on the PR head.

## 10. Delivery and remaining gates

Backend, React and Flutter are implemented and published as unmerged drafts. The [delivery and acceptance record](../implementation/SUPPLIER_CATALOG_DELIVERY.md) separates local checks, author-reported client checks, rehearsal evidence and unrun checks. The [defense Knowledge Pack](../implementation/SUPPLIER_CATALOG_KNOWLEDGE_PACK.md) explains the implemented choices. Independent human review, combined-head integration, applicable exact-head CI and native Android acceptance remain required. Historical pre-implementation approvals are not inferred.
