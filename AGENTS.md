# BuildPro engineering instructions

BuildPro is a university B2B construction procurement platform. Deliver approved Issue scope across one backend, Web and Android-first Mobile; do not regenerate the existing applications.

## Start and authority

- Inspect branch, status and relevant code before edits; preserve unrelated tracked/untracked work. Read scoped instructions for every directory you change, even when launched at root.
- Use [source authority](docs/ai/SOURCE_OF_TRUTH.md), [goals](GOALS.md), and existing requirements. Distinguish APPROVED, PROPOSED, OPEN from IMPLEMENTED and NOT IMPLEMENTED. Code proves current behavior, not policy approval.
- Backend: .NET 10, ASP.NET Core, EF Core/Npgsql, PostgreSQL 18; Web: React/JavaScript/Vite; Mobile: Flutter/Dart. Inspect actual manifests, SDK pins and CI before choosing commands.
- Layout: `backend/src` and `backend/tests`; `web/src`; `mobile/lib` and `mobile/test`; `docs`; `scripts`; `.github`.

## Architecture and domain

- Keep `Api -> Application + Infrastructure`, `Infrastructure -> Application + Domain`, `Application -> Domain`; Domain has no transport/persistence dependencies. Logical modules share one deployable backend; communicate through explicit contracts.
- Clients call REST/JSON `/api/v1` only. Keep HTTP concerns in API, orchestration in Application, invariants in Domain, external services/persistence in Infrastructure. Follow [API conventions](docs/implementation/API_CONVENTIONS.md).
- Preserve [D01–D06 and their detailed guards](docs/design/DECISIONS.md): approved MR immutability; controlled RFQ cancellation; RFQ currency locked on issue; backend state machines; one immutable confirmed receipt per DeliveryItem; strict Supplier resource access.
- One RFQ has one Project and can source multiple approved requests in that Project through `RFQItemSource` alone. No `RFQMaterialRequest`. One PO has one Supplier. Do not invent entities, state codes, amendment/correction paths or additional approvals.
- Existing architecture is the implementation baseline; proposed ADRs and the [UI system](docs/ui/BUILDPRO_DESIGN_SYSTEM.md) still require formal approval. Resolve only blockers affecting the requested work; continue independent work.

## Security and database safety

- Enforce permissions on the server: active identity, roles AND organization/Project/resource scope. Supplier invitations never grant broad Project access. Do not infer tenant commercial access from System Administrator status or null organization membership.
- Never print, log or commit secrets, connection values, passwords, hashes, tokens, private keys or confidential payloads. `VITE_*` and mobile binaries are public. Use secret stores, sanitized errors and least privilege.
- Never modify, drop, recreate, truncate or automatically migrate `buildpro_dev`, shared or production databases. Database verification may mutate only an explicitly selected disposable `buildpro_test_*` PostgreSQL 18 database after checking ownership and isolation; a prefix alone is insufficient.
- Follow [migration safety](.agents/skills/ef-core-migration-safety/SKILL.md). No startup migrations/seeding, bulk invariant bypasses or silent snapshot/conflicting-migration edits.

## Implementation and verification

- Follow `.editorconfig`, existing naming and patterns. Prefer cohesive units and explicit errors; reuse shared components and token/theme values. Avoid unrelated refactors, dependencies, abstractions and optimization.
- Use [PLANS.md](PLANS.md) for substantial changes and the [execution contract](docs/ai/DEVELOPMENT_WORKFLOW.md). Ordinary reversible edits within approved scope do not need repeated permission.
- Run relevant [verification commands](docs/ai/ENGINEERING_STANDARDS.md); add meaningful regression/unit/integration tests for changed behavior, especially authorization and persistence. Report executed results, skips and blockers separately. Never claim unrun checks passed.
- Keep documentation proportional; link to the existing authority rather than copy it. Update implementation claims only with evidence.

## Git and review

- Follow [team workflow](docs/ai/DEVELOPMENT_WORKFLOW.md). Prefer a focused branch/worktree from verified main; inspect remote freshness. New branches must use `feature/<issue-number>-<short-description>`, `fix/<issue-number>-<short-description>`, `docs/<short-description>`, `chore/<short-description>`, `refactor/<short-description>` or `test/<short-description>`. Choose by task type, independent of the author or AI tool; `codex/` is not a default prefix. Preserve existing branch names and Pull Requests.
- Each approved feature must have its own branch and Pull Request. A feature may contain one or multiple meaningful Conventional Commits; prefer logically scoped commits for larger changes. Never combine unrelated features in the same commit or Pull Request.
- Assigned-feature authorization: when a developer assigns an approved feature for implementation, complete **GitHub Issue → Branch → Plan → Implement → Test → Commit → Push → GitHub Comments → Pull Request targeting main** autonomously. This standing authorization includes focused Conventional Commits, normal pushes to the task's feature branch, meaningful related Issue/PR comments, and PR creation targeting `main`; do not ask again for each step. A plan-only or review-only request does not authorize implementation/publication.
- Permanent restriction: Codex must NEVER merge Pull Requests, enable auto-merge, or push directly to `main` (including force pushes or API ref/content updates). Human maintainers alone merge after review and CI. Never bypass branch protection or interpret account permissions as authority to merge.
- Before publishing verify repository, current feature branch, explicit destination ref, task-only staged diff, test evidence and credential safety. Use the authenticated connector when shell Git is unavailable; report actual capabilities and failures. Preserve branch history: no force push or unrelated Issue/PR edits. Deployment, repository settings and global/tool/account changes still need separate authorization.
- Never reset, stash, clean or discard unrelated changes. Keep comments useful: decisions, blockers, verification evidence or review handoffs; avoid repetitive status spam and confidential details.
- Reviews prioritize correctness, security, integrity, authorization, architecture, tests and compatibility. Give actionable severity and file locations; passing tests alone are not approval. Human review and required CI precede any human-performed merge; Codex never merges.

## Skills and completion

- Discover [project skills](.agents/skills) by `name`/`description`; load only those relevant to the task. Explicit invocation: `$feature-planning` or `$code-review`. If a skill is unavailable in the client, read its `SKILL.md` directly and report that fallback.
- Route exploration to `repository-analysis`; Issue planning to `feature-planning`; scoped delivery to `feature-implementation` plus the relevant backend/React/Flutter skill. Add domain/migration/API/security/UI/test/review skills when their subject is affected. See [roles and routing](docs/ai/AGENT_RESPONSIBILITIES.md).
- Roles are logical responsibilities, not automatically running agents. Delegate only when explicitly requested by the user or applicable instructions; assign disjoint edit ownership, one owner for shared files, and review handoffs.
- Done for an assigned implementation means acceptance criteria evidenced, checks completed or blockers stated, self-review complete, impacts/docs accurate, task-only commits pushed, a meaningful related GitHub update posted and a PR targeting `main` opened. Report publication blockers honestly. Codex never merges, enables auto-merge or pushes to `main`.
- Start responses with a brief concept/outcome overview; keep routine reports concise. Use [report templates](docs/ai/REPORT_TEMPLATES.md) only as warranted.
