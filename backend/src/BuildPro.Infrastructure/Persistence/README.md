# Persistence Foundation

`BuildProDbContext` maps Organization, User, Role, UserRole, MaterialCategory, Material, Project and ProjectMember plus the separately approved technical AuthenticationSession model. The initial migration creates four Identity business tables; `20261024181141_AuthenticationSessions` adds only the session table, checks, indexes and RESTRICT user FK; `20261025190103_AddMaterialCatalog` additively creates the two approved global catalog tables, checks, indexes and RESTRICT category FK. EF migration history is separate. The 30-entity logical business specification is unchanged. Schema changes and seed data are never applied at application startup.

Step 5.5.2 decisions approved in chat: UUIDv7; UTC application timestamps; uppercase constrained status/type/role codes; global canonical-email uniqueness; RESTRICT deletes; IdentityV3 SHA512/220000-iteration salted hashes. Names are varchar(200), email varchar(254), role code varchar(64), role name varchar(100), status/type varchar(32), and password hash text. No extra logical fields or business tables are introduced.

Email normalization uses PostgreSQL `lower(btrim(value, E' \\t\\n\\r\\f\\013'))` both during SaveChanges and in the canonical-form CHECK. PostgreSQL determines Unicode casing under the database's default collation; CLR casing/trim is deliberately not applied. Lookups in future features must use the same expression. Whitespace trimmed is space, tab, LF, CR, FF and vertical tab. Existing role codes cannot be changed through SaveChanges.

Material Catalog persistence follows the approved [database contract](../../../../docs/design/MATERIAL_CATALOG_DATABASE_CONTRACT.md): application-generated UUIDv7 keys, bounded canonical Unicode text, normalized uniqueness and `ON DELETE RESTRICT`. Npgsql does not model arbitrary expression indexes, so the two normalized unique indexes are explicit SQL in `AddMaterialCatalog`. Material and category mappings use PostgreSQL system `xmin` as a shadow concurrency token; `AddMaterialCatalogConcurrency` records that model transition without physical schema DDL. Typed Application update commands own Domain mutation and referenced-record policy; the PostgreSQL adapter executes those commands atomically while retaining DbContext lifetime, current-actor revalidation, sorted Identity → Category → Material locks, provider translation and the fail-closed inbound-Material-FK coverage check. No organization key, deletion operation or startup migration is present.

Organization-less accounts require an explicit SYSTEM_ADMINISTRATOR assignment. Controlled domain operations enforce this; SaveChanges additionally locks affected user rows in sorted order and validates final persisted assignments inside a READ COMMITTED transaction. Failed saves roll back, including to a savepoint inside caller-owned transactions. Use these operations, not ExecuteUpdate/raw SQL, for account and role changes: bulk/direct SQL bypasses application invariants. ADR-007 adds sorted organization → user → session locking and atomic session revocation for persisted security changes. Organization status writers take exclusive parent locks; ordinary identity writers/login take shared parent locks. Membership is rechecked after user-lock waits; retry on an unplanned parent instead of acquiring it out of order. Technical activity/logout updates lock only session rows. Tracked session modification/deletion is rejected; use the guarded session store. Null organization membership is never an authorization grant. See [schema](../../../../docs/design/AUTHENTICATION_SESSION_SCHEMA.md), [session contract](../../../../docs/architecture/AUTHENTICATION_SESSION_CONTRACT.md) and [executed evidence](../../../../docs/implementation/AUTHENTICATION_VERIFICATION.md).

From the repository root:

```sh
dotnet tool restore
# Set BUILDPRO_MIGRATIONS_CONNECTION_STRING to an isolated PostgreSQL 18 buildpro_test_* database.
dotnet ef dbcontext info --project backend/src/BuildPro.Infrastructure --startup-project backend/src/BuildPro.Api
dotnet ef database update --project backend/src/BuildPro.Infrastructure --startup-project backend/src/BuildPro.Api
# Set BUILDPRO_TEST_CONNECTION_STRING to the same disposable database.
dotnet test backend/BuildPro.slnx
```

Both test and design-time entry points reject names outside buildpro_test_*. Tests truncate only the explicitly configured test database; never supply valuable data. PostgreSQL tests explicitly skip without the test variable; the separate Identity Persistence CI workflow supplies PostgreSQL 18 and runs them. Normal API runtime still uses ConnectionStrings:BuildPro and does not migrate it. Do not point migration tooling at buildpro_dev.

## Project Management foundation

Project and ProjectMember add eight logical columns through one additive migration after Catalog concurrency. See the [approved contract](../../../../docs/design/PROJECT_MANAGEMENT_CONTRACT.md) and [Knowledge Pack](../../../../docs/implementation/PROJECT_MANAGEMENT_FOUNDATION.md). Both entities map shadow system xmin, without physical xmin DDL. The guarded Project store owns current Manager/member eligibility, ordered locks and atomic creator enrollment. It is not registered/exposed as a Project HTTP API in this milestone. FKs alone do not enforce same-organization/activity/type policy. Original Identity/Auth/Catalog migration history and contracts remain intact.
