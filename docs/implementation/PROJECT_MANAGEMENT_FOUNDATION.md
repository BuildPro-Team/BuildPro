# Project Management foundation — Engineering Knowledge Pack

Historical Step 3 evidence below is preserved. Step 4 now adds the backend APIs and resource authorization; see the [current backend Knowledge Pack](PROJECT_MANAGEMENT_BACKEND.md). React/Flutter Project integration remains pending.

Issue [#22](https://github.com/BuildPro-Team/BuildPro/issues/22), Step 3 / Milestones A+B, 2026-10-27. [Requester approval](https://github.com/BuildPro-Team/BuildPro/issues/22#issuecomment-6449753366). Baseline main: ffe7b0b09e02ae7852cc63ee9c17a2717273b213. [Plan](../ai/plans/22-project-management.md).

## Implemented scope and key files

- [Project aggregate](../../backend/src/BuildPro.Domain/Projects/Project.cs), [membership](../../backend/src/BuildPro.Domain/Projects/ProjectMember.cs), [name validation](../../backend/src/BuildPro.Domain/Projects/ProjectName.cs): controlled creation, automatic creator participation, exact Unicode/UTC/UUID policy, terminal completion, completed rename protection and continuing access administration.
- [Application persistence port](../../backend/src/BuildPro.Application/Projects/ProjectPersistenceContracts.cs) and [revision binding](../../backend/src/BuildPro.Application/Projects/ProjectRevision.cs): internal-layer contracts, not HTTP DTOs/endpoints.
- [PostgreSQL store](../../backend/src/BuildPro.Infrastructure/Projects/PostgresProjectStore.cs): atomic create/rename/complete/add/remove; current Manager, organization/type and candidate revalidation; sorted parent locks, stale-grant protection and explicit failures.
- [Project mapping](../../backend/src/BuildPro.Infrastructure/Persistence/Projects/ProjectConfiguration.cs), [member mapping](../../backend/src/BuildPro.Infrastructure/Persistence/Projects/ProjectMemberConfiguration.cs), [DbContext](../../backend/src/BuildPro.Infrastructure/Persistence/BuildProDbContext.cs): exact eight business columns, restrictive relationships, lookup indexes and shadow xmin.
- Migration 20261027182341_AddProjectManagement plus designer/snapshot add only projects and project_members after the current four-migration baseline. Generated PostgreSQL SQL has no physical xmin DDL.
- [Domain tests](../../backend/tests/BuildPro.UnitTests/Projects/ProjectTests.cs), [PostgreSQL tests](../../backend/tests/BuildPro.IntegrationTests/Projects/ProjectPersistenceTests.cs). Existing Identity/Catalog schema assertions and explicit fixture cleanup are updated for the additive tables.

The 30-entity logical model remains unchanged: eight business entities and the approved technical session table are now persisted. [Domain/database contract](../design/PROJECT_MANAGEMENT_CONTRACT.md) and [nine-operation API contract](../architecture/PROJECT_MANAGEMENT_API_CONTRACT.md) are authoritative refinements.

## Request/transaction flow

Future API → trusted actor/Application use case → IProjectStore → PostgreSQL transaction. Currently the write adapter is deliberately not registered/exposed through Project routes. Domain has no EF/HTTP dependencies.

A guarded write starts READ COMMITTED, locks the current construction organization shared, establishes scoped actor/Project authority, locks affected same-org Users shared in UUID order, rechecks current eligibility, then locks the Project and rechecks ownership/state/revision. Creation inserts Project and creator membership together; any insert failure rolls back both. Member additions never overwrite an existing grant; removals compare the target grant version and delete only that association.

Project revision binds identity, xmin, name/status/created time. Member revision binds Project/User, xmin/join time and authorized display projection. Times are canonical UTC microseconds so insertion/reload does not alter a token due to precision conversion. A no-op rename leaves xmin unchanged; child mutations do not implicitly version their parent.

Role/status writers keep the existing exclusive User/session-revocation discipline. No transaction takes a Project lock and then acquires Identity parents. Membership inactivation retains the row; explicit removal deletes it. Future supported organization reassignment and Task assignment/removal must coordinate these relationships under an approved policy.

## Authorization and integration boundary

Foundation checks are necessary but do not prove future endpoint/read authorization. Managers have own-construction-org management authority independent of membership. E/P resource reads will require current membership; roster/selector are Manager-only. Supplier invitations and Administrator-only identity confer no tenant Project capability.

Web cookies/CSRF and native bearer/secure storage are unchanged. No Project controller, business read directory, resource API policy, generated Project OpenAPI endpoint, React Project screen or Flutter Project screen is implemented. Issue stays OPEN.

## Migration safety and rollback

Only new task-owned disposable PostgreSQL 18.6 databases are used. Local verification checks exact cluster data directory, UID, owner-only Unix socket, no TCP listener, version and database owner before commands. Test fixture applies migrations and explicitly truncates the disposable test tables. The separate upgrade test creates a fresh owned sibling database on that same verified cluster, verifies its owner and drops only that test-owned database afterward. No shared/development/production target is used.

Clean apply and prior-main upgrade are separate database paths. Existing Identity/password/roles/session verifier and Catalog records must survive upgrade. The four existing migrations remain unchanged. Future migrations reserve one snapshot owner and regenerate only their own unmerged migration after integrating intervening schema changes.

Down drops the two new tables and is destructive after valuable data exists; prefer reviewed forward fixes. Do not run Down against shared/production data as routine rollback. No startup migration/seeding or blanket CASCADE reset.

## Verification evidence

Toolchain: task-local official .NET SDK 10.0.402, SHA-512 verified against official release metadata; repository-local EF 10.0.13; PostgreSQL 18.6. Global SDK/pins unchanged. Existing package cache was used; cache-only restore disabled online NuGet audit for that invocation (no dependency changes; dependency audit is not claimed).

| Check | Actual result |
| --- | --- |
| dotnet restore backend/BuildPro.slnx --ignore-failed-sources -p:NuGetAudit=false | Passed |
| dotnet tool restore --ignore-failed-sources | Passed, pinned EF 10.0.13 |
| dotnet build backend/BuildPro.slnx -c Release --no-restore | Passed, zero warnings/errors after correcting two upgrade-test compilation errors |
| EF migration generation and SQL review | Passed: two tables, eight business columns, composite membership key, three RESTRICT FKs; no physical xmin/destructive Up SQL |
| dotnet test backend/BuildPro.slnx -c Release --no-restore --logger trx | Passed: 114 Unit + 137 API/PostgreSQL integration = 251; 0 failed, 0 skipped. Existing Authentication/Identity/Catalog included |
| EF has-pending-model-changes | Passed: no pending model changes |
| New C# whitespace verification | Passed; inherited unrelated formatting not rewritten |
| AI configuration validator / tests | Passed: 37 files, 16 skills; 17 tests, 0 failed/skipped with --test-isolation=none |
| Changed-document local links / git diff --check | Passed |
| Web/Flutter/native Project tests | Not run: no Project client/API implementation in this milestone |

All dotnet commands use an ignored task runner that validates the isolated database environment and never prints connection values. An initial restore was cancelled to select the existing package cache; it is not represented as a successful restore.

## Self-review and remaining gates

Self-review found that the provider execution strategy can wrap a transient save error inside InvalidOperationException → DbUpdateException → NpgsqlException. A focused regression failed before correction; guarded unwrapping now returns Unavailable without replay or partial creation. The final suite also checks EF rejects persisted ownership/creation/join-time changes. No actionable foundation correctness/security/migration findings remain after the fix; this is not human approval.

GitHub CI and another developer's human review remain separate, unclaimed gates. This foundation is published on its feature branch without a final full-feature PR, and Issue #22 remains open. No API/client/native Project completion is claimed.

## Five defense questions and answers

1. **Why does ProjectMember have a composite key?** Membership identity is the Project/User pair. PostgreSQL prevents duplicate grants; rejoining creates a new row/version rather than overwriting history metadata in place.
2. **Why can membership change after completion?** Business detail immutability is separate from access administration. Managers must still revoke historical resource access, while a removed Manager row does not remove org-wide role authority.
3. **How is creation atomic?** The Domain creates the Project with its creator membership; one PostgreSQL transaction persists both. A deliberately failed membership insert verifies rollback of the Project too.
4. **Why shadow xmin rather than a revision business column?** PostgreSQL already versions rows. EF uses that system token, and a resource-bound digest ties it to the representation/grant. Generated SQL is reviewed to ensure no physical xmin column is created.
5. **What prevents cross-tenant membership?** Domain eligibility plus current PostgreSQL actor/organization/candidate checks under locks. A simple FK proves existence only. Future APIs must add scoped query and HTTP permission enforcement; client hiding alone is insufficient.

## Step 4 — Backend APIs and resource authorization

Implement ProjectsController and strict request/response/If-Match/error/activity/cache helpers; Application services and scoped list/detail/member/eligible-selector query ports; Infrastructure authorized read projections with count-before-pagination safety and current identity/resource checks. Register the guarded store plus the unconfigured-store behavior through DI without exposing partial routes.

Publish and test exact OpenAPI for all nine approved operations, security alternatives, DTOs, statuses, ETag/If-Match and explicit expectedProjectRevision. Roster etag and add-response ETag must let both clients remove the correct grant safely.

Add API tests for anonymous/inactive/revoked/multi-role callers, two buyer tenants, Supplier/Admin-only denial, organization type, direct IDs/names/counts, candidate enumeration, CSRF versus bearer, no-store/activity, stale/no-op/racing commands, invalid JSON/media/body and sanitized outages. Run the existing Auth/Catalog suite with owned PostgreSQL.

Then integrate React/Flutter auth-owned generation-safe transports and UI in their assigned milestones, including real trusted HTTPS and separate Android OS-store/navigation evidence. No Step 4 implementation starts in this foundation task.
