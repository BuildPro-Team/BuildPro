# Prompt library

These examples use the [execution contract](DEVELOPMENT_WORKFLOW.md). Replace the Issue number/context. Assigned implementation requests authorize task commits, feature-branch pushes, meaningful related GitHub comments and a PR targeting `main`. Codex must never merge PRs, enable auto-merge or push to `main`; planning/review-only prompts do not expand scope.

## Plan an Issue

> Use $repository-analysis and $feature-planning to plan GitHub Issue #N. Read acceptance criteria and relevant authority, inspect current implementation, identify dependent OPEN decisions, affected files/layers, API/database/client impacts, ownership and tests. Produce a concise plan. Do not implement yet.

## Implement an approved Issue

> Implement GitHub Issue #N using $feature-implementation and the relevant scoped skills. Read AGENTS.md and scoped instructions, inspect branch/status and preserve unrelated changes. Present a concise plan, implement only approved scope, test, self-review and report acceptance evidence, security/database impacts and remaining risks. Complete the authorized Issue → Branch → Plan → Implement → Test → Commit → Push → GitHub Comments → Pull Request targeting main workflow. Stage only task-owned changes, report real checks/blockers, and return PR URL and commit SHA. Never merge, enable auto-merge or push to main. Do not deploy.

## Authentication planning checkpoint

> Plan Authentication using $feature-planning, $backend-development and $security-authorization-review. Reuse existing Identity persistence/password hashing. Identify SEC-02/06 and ADR-007 session/storage/logout/revocation decisions, model additions requiring approval and Web/Mobile integration dependencies. Do not select an unresolved session design or implement login yet.

## Catalog planning checkpoint

> Plan Material Catalog using $feature-planning, $domain-model-review and $api-contract-review. Review MaterialCategory/Material versus SupplierMaterial, SEC-08 visibility/ownership, Manager Limited permissions and the auth dependency. Identify a safe independent slice and tests without inventing missing permissions or exposing unprotected CRUD.

## Migration review

> Use $ef-core-migration-safety to review the supplied EF migration, entity configurations, designer and snapshot read-only. Check keys/constraints/indexes, tenant chains, migration order, pending model changes, baseline upgrade compatibility and data preservation. Do not connect to any database unless a disposable target is explicitly approved and verified; never modify buildpro_dev. Report findings and unrun verification.

## Focused review

> Use $code-review and the relevant security/API/UI skills on this diff against Issue #N. Do not edit code. Return actionable findings with severity, file/line, failure scenario and suggested correction, followed by coverage gaps and readiness. Tests passing do not imply approval.

## Verify and report

> Use $test-and-verification and $integration-readiness-review for Issue #N. Execute relevant safe repository commands, separate passes/failures/skips/blockers and map acceptance criteria to evidence. Report the actual tested revision/environment, compatibility, security/database implications and local PR summary. Do not publish anything.
