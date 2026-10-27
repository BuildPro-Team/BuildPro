# Issue #22 — Project Management

Owner for this foundation: task feature owner; shared DbContext/snapshot/docs have one implementation owner. Human security/migration review remains required.

## Approval and scope

[Requester approval](https://github.com/BuildPro-Team/BuildPro/issues/22#issuecomment-6449753366), 2026-10-27, accepts the seven Step 2 decisions. Baseline: verified remote main ffe7b0b09e02ae7852cc63ee9c17a2717273b213. Worktree: feature/22-project-management; original checkout's seven edits are excluded.

This assignment implements Milestones A/B only: approved contracts, Project/ProjectMember Domain, PostgreSQL mappings/migration, guarded persistence commands, tests and evidence. No controllers, Project API exposure, React or Flutter screens. Issue remains open. No final full-feature PR in this step.

## Plan and acceptance

1. Record approved domain/database/API contracts, preserving D01–D06/SEC-08 and the eight logical fields.
2. Domain: exact Unicode policy, UUIDv7/UTC, ACTIVE→COMPLETED, completed rename denial, eligible same-org members, creator enrollment.
3. Persistence: restrictive FKs/composite membership key, checks/indexes, shadow xmin; transactional Manager commands, current identity checks and deterministic Organization→Users→Project locks.
4. Generate additive migration after Catalog baseline; review PostgreSQL SQL and snapshot. Update explicit disposable-test cleanup and migration-count regressions.
5. Unit tests plus owned isolated PostgreSQL 18 tests: fresh apply, baseline upgrade, parity, constraints, negative eligibility, rollback and stale/concurrent updates/removals. Run existing Auth/Catalog regressions.
6. Verify scoped formatting, documentation links/AI checks, task-only diff and original fingerprints. Commit/push only feature branch; useful Issue evidence update; no merge/Issue close.

## Boundaries, dependencies and rollback

API resource authorization/query/pagination services and client auth hooks follow in Step 4 and later; persistence Manager command checks do not prove endpoint authorization. Member ETag data must reach both clients through the future roster contract.

Toolchain must match global.json; task-local SDK only, no global changes. EF tooling/test targets must be explicitly owned disposable buildpro_test_* PostgreSQL 18 databases with checked cluster identity/owner/isolation. Never touch buildpro_dev.

One migration owner; reverify main before generation/publish, preserve applied migrations and regenerate only this task's unmerged migration if needed. Additive schema rollback must preserve created Project data: prefer forward fixes after data exists; no routine destructive Down.

## Progress

2026-10-27: approval read; Git fetch and remote/local object verified; clean feature worktree created. Seven original modifications fingerprinted. Implementation and verification evidence will be recorded in the foundation Knowledge Pack.


2026-10-27 completion: approved contracts recorded; Domain and guarded persistence implemented; AddProjectManagement generated and PostgreSQL SQL reviewed. Final local result: 114 Unit + 137 API/PostgreSQL tests, 0 failures/skips; Release build 0 warnings/errors; model parity, new-file whitespace, AI validator/17 tests and local links pass. Self-review storage-error regression reproduced and fixed. Task-only publication follows; API/React/Flutter remain pending, no final PR in this step.
