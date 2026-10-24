---
name: ef-core-migration-safety
description: "Create or review BuildPro EF Core migrations when entity mappings/schema change, checking ordering, snapshot parity, PostgreSQL compatibility and isolated database safety."
---

# Ef Core Migration Safety

## Trigger and preconditions

Approved schema scope, latest reviewed main/snapshot, migration owner/order and explicit create-versus-review request. Read-only review needs no database. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Backend rules](../../../backend/AGENTS.md)
- [Persistence/tool contract](../../../backend/src/BuildPro.Infrastructure/Persistence/README.md)
- [Explicit tooling variable](../../../backend/src/BuildPro.Infrastructure/Persistence/BuildProDbContextFactory.cs)
- [Name guard](../../../backend/src/BuildPro.Infrastructure/Persistence/IsolatedDatabaseGuard.cs)
- [Migrate/truncate behavior](../../../backend/tests/BuildPro.IntegrationTests/Identity/PostgresFixture.cs)
- [Schema invariants](../../../docs/design/DATABASE_RULES_AND_CONSTRAINTS.md)
- [EF commands](../../../docs/ai/ENGINEERING_STANDARDS.md)

## Workflow

1. Compare model/configurations, migration Up/Down, designer and snapshot. Check PK/composite keys, FK/delete/nullability/check/unique constraints, index purpose, tenant relationships and SQL/provider behavior.
2. Coordinate one owner for DbContext/snapshot and migration sequence. Update from reviewed main before generation; regenerate only your own unmerged migration after an earlier migration integrates, never rewrite an applied migration.
3. Use the repository-local EF tool. Generation/parity commands invoke the design-time factory: require BUILDPRO_MIGRATIONS_CONNECTION_STRING pointing to an explicitly selected disposable buildpro_test_* target even when no data change is planned. Never display the value.
4. Before any database command verify target host/name, ownership, disposability and PostgreSQL 18 separately; prefix alone does not establish safety. Keep BUILDPRO_TEST_CONNECTION_STRING isolated too: fixtures migrate and truncate. If no target is approved, stop database commands and continue static review.
5. When authorized, verify clean migration apply and upgrade from the previously merged schema on separate disposable databases, inspect generated SQL, test constraint/concurrency behavior and run has-pending-model-changes. Evaluate old/new API compatibility and data-preserving forward fix/rollback limits.

## Verification

Build/tests plus snapshot/model parity; migration reapply/upgrade evidence and isolation negatives when available. Report all unexecuted commands and target checks without connection values.

## Deliverables

Migration/designer/snapshot only when creation requested; otherwise read-only findings. Include ordering, data-loss/compatibility analysis, verification and rollback limitations.

## Safety boundaries

Never modify buildpro_dev/shared/production data, use startup migrations, drop data to pass tests, connect using inherited unknown targets, bypass IsolatedDatabaseGuard, or resolve snapshot conflicts by taking one side. No mutation without a verified disposable target.
