# BuildPro — Material Catalog Database Contract

**Decision status:** **APPROVED** for BuildPro MVP on 2026-10-25 by the project owner for Issue #12.

**Implementation status:** Milestones 3A–4C implement controlled creation/update, EF Core mappings, PostgreSQL constraints/indexes, the additive catalog migration, shadow `xmin` concurrency, strong ETag/`If-Match` PATCH operations and fail-closed coverage for currently implemented Material foreign keys. No implemented business table currently references Material; future reference entities must add detectors and tests. DELETE remains **NOT IMPLEMENTED**.

**Scope:** The existing `MaterialCategory` and `Material` entities only; this contract adds no logical field, business entity or organization ownership.

This contract resolves the Material Catalog validation, duplicate, safe-update and concurrency decisions left open by [SEC-08](../architecture/SECURITY_AND_AUTHORIZATION.md#431-sec-08--global-shared-material-catalog). The logical fields and cardinality remain those in the [ERD](ERD.puml), [Data Dictionary](DATA_DICTIONARY.md) and [Domain Model](DOMAIN_MODEL.md).

## 1. Approved catalog boundary

- `MaterialCategory` and `Material` form one global shared catalog. Neither table has `organization_id`.
- `MaterialCategory` has a one-to-many relationship with `Material`; each `Material` has exactly one required category.
- Identifiers are application-generated UUIDv7 values. PostgreSQL stores them as `uuid`, has no identifier default and rejects the all-zero UUID.
- `DefaultUnit` remains text. There is no `UnitOfMeasurement` entity, enum or automatic unit conversion.
- `MaterialCategory` and `Material` deletion is not an MVP business operation. All catalog foreign keys use `ON DELETE RESTRICT`; no cascade is permitted.
- `SupplierMaterial` remains a separate feature and does not alter shared-catalog ownership or duplicate rules.

## 2. Approved PostgreSQL shape

### `material_categories`

| Column | PostgreSQL representation | Nullability | Rule |
|---|---|---|---|
| `material_category_id` | `uuid` | `NOT NULL` | UUIDv7 primary key; no database default; reject all-zero UUID |
| `name` | `character varying(100)` | `NOT NULL` | Canonically boundary-trimmed, non-empty and globally unique case-insensitively |

Required keys and indexes:

- `pk_material_categories` on `material_category_id`.
- `ux_material_categories_name_normalized` on the approved normalized name expression.

### `materials`

| Column | PostgreSQL representation | Nullability | Rule |
|---|---|---|---|
| `material_id` | `uuid` | `NOT NULL` | UUIDv7 primary key; no database default; reject all-zero UUID |
| `material_category_id` | `uuid` | `NOT NULL` | FK to `material_categories.material_category_id` with `ON DELETE RESTRICT` |
| `name` | `character varying(200)` | `NOT NULL` | Canonically boundary-trimmed and non-empty |
| `default_unit` | `character varying(32)` | `NOT NULL` | Canonically boundary-trimmed, non-empty, case-preserving Unicode without control characters |
| `specification` | `text` | nullable | Canonically boundary-trimmed; blank becomes `NULL`; maximum 2000 Unicode scalar values |

Required keys and indexes:

- `pk_materials` on `material_id`.
- `fk_materials_material_categories` from `material_category_id` with `ON DELETE RESTRICT`.
- `ix_materials_material_category_id` for category filtering and FK traversal.
- `ux_materials_category_name_normalized` on `(material_category_id, normalized material name)`.

`DefaultUnit` and `Specification` do not participate in the material duplicate key. The same normalized Material name may exist in different categories, but not twice in the same category.

## 3. Text normalization and validation

### 3.1 Boundary whitespace

The Domain and PostgreSQL mapping must trim exactly this Unicode White_Space set from the beginning and end of catalog text:

```text
U+0009–U+000D, U+0020, U+0085, U+00A0, U+1680,
U+2000–U+200A, U+2028, U+2029, U+202F, U+205F, U+3000
```

- Internal whitespace is preserved; it is not collapsed.
- Case is preserved in stored/display values.
- No NFC/NFKC normalization is performed in the MVP. Strings with different Unicode scalar sequences remain distinct unless the approved trim and case-insensitive comparison make them equal.
- Maximum lengths are counted as Unicode scalar values in .NET and with PostgreSQL `char_length`, not as UTF-16 code units or UTF-8 bytes.
- Invalid UTF-16 sequences are rejected before persistence; catalog values must be valid Unicode text.

The future PostgreSQL checks and normalized indexes must use `btrim` with the explicit character set above, rather than default `btrim`, so direct database writes follow the same boundary rule as the Domain.

### 3.2 Case-insensitive duplicate comparison

PostgreSQL is authoritative for duplicate comparison:

```text
normalized key = lower(explicit_unicode_btrim(value))
```

`lower` uses the database collation. Application code must not attempt to prove uniqueness with CLR casing rules; it may provide an early check, but the unique database index is the final race-safe enforcement.

### 3.3 Field behavior

- Category and Material names are required after boundary trimming and are limited to 100 and 200 Unicode scalar values respectively.
- `DefaultUnit` is required after trimming and limited to 32 Unicode scalar values. It rejects Unicode control characters in the C0/C1 ranges (`U+0000–U+001F`, `U+007F–U+009F`) even when they occur at a boundary. Values such as `m²`, `m³` and Arabic unit text remain valid and case-preserving.
- A `null`, empty or boundary-whitespace-only `Specification` becomes `NULL`. A non-empty specification is boundary-trimmed and limited to 2000 Unicode scalar values.
- The `AddMaterialCatalog` database `CHECK` constraints mirror required/non-empty, canonical trim, length and `DefaultUnit` control-character rules; isolated PostgreSQL 18 tests verify the provider/server behavior.

## 4. Safe updates and reference integrity

No update method is added in Milestone 3A because safe reference checking cannot be completed before the referencing tables and Application transaction boundary exist.

When updates are implemented:

1. `Name`, `MaterialCategoryId`, `DefaultUnit` and `Specification` are semantic Material fields.
2. Once any implemented business record references a Material, all four semantic fields are immutable. A new catalog entry is required for a meaningfully different material.
3. A category name is immutable once any Material in that category has a business reference. This prevents a category rename from changing the historical classification of referenced Materials.
4. The reference set includes every implemented direct Material FK. Under the approved model this includes `TaskMaterialRequirement`, `SupplierMaterial`, `MaterialRequestItem` and `RFQItem`. Downstream Quotation, Purchase Order and Delivery meaning is already traced through those source records.
5. A feature that implements another Material reference must extend the reference detector and its PostgreSQL integration tests in the same change. It must not leave a placeholder query for a table that does not yet exist.
6. No reference-checking capability may be claimed until all currently implemented Material FK paths are queried transactionally.

The future write transaction uses this lock protocol:

1. Start one short transaction.
2. Lock affected category rows in sorted identifier order, then affected Material rows in sorted identifier order. The semantic update path uses `FOR UPDATE`.
3. Any command creating a Material reference obtains `FOR KEY SHARE` on the target Material before inserting the reference. This serializes reference creation against the update check.
4. Query every implemented reference table while holding the locks. Reject the semantic update if any reference exists.
5. Apply uniqueness, validation and optimistic-concurrency checks, then commit atomically. Any failure rolls back the whole operation.

This protocol is an approved implementation requirement for the future update use case, not evidence that update or reference checking exists today.

## 5. Concurrency and conflict contract

- PostgreSQL `xmin` is the implemented optimistic-concurrency mechanism, mapped by EF Core as a shadow/store concurrency token. It adds no business property or physical logical column to the approved ERD.
- Detail, POST and PATCH responses emit a strong resource-bound `ETag`; PATCH requires exactly one strong `If-Match` value.
- A stale valid conditional update returns `412 Precondition Failed`.
- Duplicate, referenced-record immutability and other current-state business conflicts return `409 Conflict`.
- Field/domain validation remains a validation error under the shared API conventions. Database/provider details and constraint names must not be exposed.
- Writes are not blindly retried after an ambiguous or stale result; the client reloads the current representation before another user-directed attempt.

## 6. Milestone 3B implementation boundary

Phase 3B adds only the two EF Core configurations, two `DbSet` properties and the reviewed additive `20261025190103_AddMaterialCatalog` migration after the `AuthenticationSessions` baseline. The migration, designer and snapshot reproduce the EF-representable contract; the migration explicitly creates the two normalized expression indexes that Npgsql does not represent in model metadata. Fresh apply, baseline upgrade, reapply, constraint behavior, duplicate races and model parity were verified on an explicitly owned, isolated disposable PostgreSQL 18 database.

Phase 3B adds no update operation, reference-check placeholder, organization key, unit entity/enum, deletion endpoint or unapproved field. Reference-safe updates and HTTP ETag handling remain later implementation work.
