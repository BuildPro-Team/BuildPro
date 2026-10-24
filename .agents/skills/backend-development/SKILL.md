---
name: backend-development
description: "Implement ASP.NET Core BuildPro services, domain behavior, persistence adapters or HTTP endpoints when an approved feature affects the .NET backend."
---

# Backend Development

## Trigger and preconditions

Approved contract/domain rules, backend scope instructions and actual csproj dependencies; identify session/permission blockers. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Backend-specific invariants](../../../backend/AGENTS.md)
- [Implemented Identity rules](../../../backend/src/BuildPro.Infrastructure/Persistence/README.md)
- [Current API behavior](../../../docs/implementation/API_CONVENTIONS.md)
- [Layer/module proposal and invariants](../../../docs/architecture/ARCHITECTURE_BASELINE.md)

## Workflow

1. Trace the existing use-case boundary and dependencies; keep Domain independent of EF/HTTP and Application orchestration separate from API presentation.
2. Use controlled domain operations, validation and maintainable application services/interfaces. Preserve Identity email/hash/UTC/role/locking semantics; never bypass them with bulk writes.
3. Map explicit DTOs under /api/v1, sanitize errors, propagate cancellation and enforce server role AND tenant/resource authorization on reads and commands.
4. Add unit/domain tests plus API/integration/negative authorization tests appropriate to the changed contract. Route schema changes through ef-core-migration-safety.

## Verification

Run relevant build/tests from engineering standards; real PostgreSQL evidence is needed for its constraints, translation and concurrency, and skips are reported.

## Deliverables

Cohesive backend changes, contract and tests, with authorization/database implications and actual evidence.

## Safety boundaries

Do not add proposed auth/session/entity designs or public business endpoints without resolved permissions; never run startup migrations or touch development data.
