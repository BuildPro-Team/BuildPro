# Proportional output templates

Use only the sections warranted by the change; keep routine reports short. Link evidence and approved decisions rather than duplicating authority. Never replace unknowns with invented success.

## Feature implementation plan

- Issue / approved acceptance criteria / non-goals:
- Baseline / inspected references / blockers:
- Modules, layers, affected files and shared-file owners:
- Dependencies and implementation steps:
- API / database / Web / Mobile impact:
- Security and domain invariants:
- Tests, acceptance evidence, review checkpoints and rollback:

## Architecture impact

- Trigger and current behavior → proposed behavior:
- Affected boundaries/contracts/dependencies:
- Existing approved rules and ADR statuses:
- Trade-off, compatibility, rollback and decision needed:

## Database migration review

- Baseline → target migration; companion designer/snapshot:
- Tables, keys, nullability, FK/delete rules, checks and indexes:
- Ownership/tenant chain, transactions, concurrency and data loss:
- Multi-developer order and prior-schema upgrade compatibility:
- Disposable PostgreSQL target verified (no connection value), commands/results:
- Pending-model parity; rollback/forward-fix limits; findings/readiness:

## Security review

- Protected action/assets, actor and resource ownership:
- Authentication/session assumptions and unresolved decisions:
- Role + organization/Project/Supplier/conversation checks:
- Spoofing/mass assignment/secret/logging exposure:
- Severity, file/line, exploit scenario, correction and negative tests:

## API review

- Endpoint/version/DTOs and authoritative use case:
- Validation, auth/resource policy and error semantics:
- Pagination/filter/sort bounds, compatibility and OpenAPI:
- Web/Mobile implications and contract-test evidence:

## Frontend review

- Screen/use case, implemented tokens/components and proposal status:
- Form/navigation/loading/error/empty/denied behavior:
- Responsive/mobile interaction, keyboard/focus/labels/contrast:
- API/session compatibility, evidence and actionable findings:

## Test report

| Command / directory / revision | Result + exit | Passed / failed / skipped | Evidence / blocker |
| --- | --- | --- | --- |
| Record only after execution | Not run until executed | Unknown until reported | Sanitized output or explanation |

Map acceptance criteria to tests/manual evidence. Identify environment and untested security/persistence/device behavior. A command that skips PostgreSQL tests is not PostgreSQL verification.

## Pull Request summary

Use the [repository PR template](../../.github/PULL_REQUEST_TEMPLATE.md). Provide Issue link, problem/result, important changes, architecture/database/security/API/UI impacts, screenshots when relevant, actual test evidence and unresolved risks. For an assigned implementation task, commit/push only its feature branch, post a meaningful related GitHub update and create/update the PR targeting `main` under standing authorization. Planning/review-only tasks do not publish; Codex never merges, enables auto-merge or pushes to main.

## Final implementation report

1. Implemented scope and acceptance status.
2. Changed files with purpose.
3. Architectural decisions (approved/proposed/open clearly separated).
4. Tests actually executed and results, skips/blockers.
5. Security/database/API/client implications.
6. Known limitations and remaining decisions.
7. Ready-for-review status, PR URL targeting main, final commit SHA, GitHub update and unresolved publication/check blockers. Codex never merges, enables auto-merge or pushes directly to main.
