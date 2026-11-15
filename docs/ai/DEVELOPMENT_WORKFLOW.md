# Development workflow

An assigned, approved implementation task carries standing authorization through publication of a feature branch and PR. Follow [root instructions](../../AGENTS.md), [planning rules](../../PLANS.md) and [authority](SOURCE_OF_TRUTH.md). Planning/review-only requests retain their stated scope.

## Branch naming and commit policy

Name new branches by task type, regardless of whether a developer or an AI tool performs the work. Use a short, lowercase, hyphen-separated description and the assigned Issue number where required:

| Task type | Required branch format |
| --- | --- |
| Feature | `feature/<issue-number>-<short-description>` |
| Bug fix | `fix/<issue-number>-<short-description>` |
| Documentation | `docs/<short-description>` |
| Maintenance | `chore/<short-description>` |
| Refactoring | `refactor/<short-description>` |
| Tests | `test/<short-description>` |

Each approved feature must have its own branch and Pull Request targeting `main`. A feature may contain one or multiple meaningful Conventional Commits. Prefer logically scoped commits for larger changes; never combine unrelated features in the same commit or Pull Request. For example, this workflow-policy maintenance task uses `chore/git-workflow-naming` with `chore(workflow): standardize branch naming and commit scope`.

`codex/` is not a default branch prefix; the tool performing the task does not determine its branch name. This policy applies to new branches. Preserve existing branches and Pull Requests, including Authentication PR #15 and its current branch; do not rename them, rewrite history or force-push to retrofit this convention. Never push directly to `main`, merge automatically or enable auto-merge. Human maintainers alone perform merges after review and required CI; Codex never merges a Pull Request.

## Issue → PR execution contract

**GitHub Issue → Branch → Plan → Implement → Test → Commit → Push → GitHub Comments → Pull Request targeting main.** Do not request repeated approval for these steps on assigned features.

1. Retrieve the assigned Issue and acceptance criteria/comments through the connector or authenticated CLI. If access fails, request the missing text; do not invent scope. An explicit setup/maintenance task may use its supplied acceptance criteria without fabricating an Issue number.
2. Inspect status/code/scoped instructions and authority. Identify dependencies, shared-file owners and OPEN decisions; continue independent work while dependent choices remain blocked.
3. Use a focused branch from verified main with the task-type naming convention above, preferably an isolated worktree when user changes exist. Give each approved feature its own branch and PR; preserve any existing task branch/PR. Confirm origin repository and the explicit branch destination. Never publish directly to `main`, including through API ref/content updates.
4. Present a concise plan for layers/database/API/UI, tests and acceptance. Persist substantial plans per PLANS.md. Assignment does not approve unresolved business policies.
5. Implement only approved scope, using Domain → Application → Infrastructure/API → clients where appropriate and reusing established patterns/components.
6. Add meaningful tests and execute relevant [checks](ENGINEERING_STANDARDS.md). Separate pass/fail/skip/blocked results, with permission/isolation, compatibility and migration checks where affected. Do not conceal failed required checks or call a blocked feature ready.
7. Self-review all changes/new files and stage only task-owned files. Run whitespace and relevant security/database/API/UI reviews. Recheck the staged allowlist, absence of secrets/unrelated changes and branch name.
8. Create one or multiple meaningful Conventional Commits automatically, preferring logically scoped commits for larger changes. Never combine unrelated features in a commit or PR. Normally push only the assigned branch using an explicit destination ref. No force pushes/history rewriting. If authentication fails, use an available authorized connector or report the limitation; never extract connector secrets or change global credentials.
9. Post meaningful GitHub comments on the related Issue/PR: concrete progress, decisions/blockers, test evidence and review handoff. Avoid duplicate comments/status spam and sensitive output. Before a PR exists, comment on the assigned Issue when supported; for tasks without an Issue, include the evidence in the PR and post a useful PR handoff comment after creation. Do not invent an Issue or use a PR-only comment tool on an ordinary Issue.
10. Create a Pull Request targeting `main` using the [PR template](../../.github/PULL_REQUEST_TEMPLATE.md), linking the assigned Issue, scope, impacts and actual validation. Create a draft when unresolved blockers warrant it; report the PR URL, final SHA and limitations. Check for an existing task PR before creating a duplicate.
11. The other developer/human reviews and resolves required CI. Codex must NEVER merge Pull Requests, enable auto-merge, or push directly to `main`, regardless of repository permissions. Do not approve your own PR or bypass protections. Deployment/settings/account/global changes require separate authorization.
12. Address review feedback within assigned scope with focused commits, normal feature pushes, relevant retests and useful PR comments. After a human merges, update dependent branches/contracts safely; never perform the merge yourself or close unrelated Issues.

## Two-developer coordination

| Owner | Initial feature | Shared dependencies to agree before coding |
| --- | --- | --- |
| Developer A | Authentication & Authorization | Session/storage/revocation ADR, principal/permission contract, API client auth hooks, Identity mappings |
| Developer B | Material Catalog | Catalog visibility/ownership and “Limited” Manager policy (SEC-08), approved auth contract, category/material fields |

The Issue/plan records feature owner, reviewers, touched shared files and dependency order. A owns auth integration and B consumes an agreed contract; B can prepare tests/layout/domain planning while auth decisions are open, without exposing unprotected CRUD. Do not commit insecure temporary bypasses.

Assign one owner per shared file: `Program.cs`, DbContext/snapshot, API contracts/client, routing/App, common layout/components/tokens/theme, manifests/lockfiles and CI. Coordinate changes in the Issue/plan before editing; stage independent feature work separately. Neither developer edits the other's working tree. Shared standards remain in root/scoped AGENTS and skills rather than copied per feature.

For migrations, reserve order with the other developer. Integrate/review one migration first; update the second feature from main and regenerate only its own unmerged migration against the latest snapshot. Do not edit applied migrations or resolve snapshot conflicts by taking one side. Validate clean apply and upgrade from the prior baseline on separate disposable PostgreSQL 18 databases; test transaction/constraint behavior and pending-model parity. See [migration safety](../../.agents/skills/ef-core-migration-safety/SKILL.md).

Before integration update the feature branch from verified main using the team's agreed merge/rebase policy; integrating main into a feature branch is distinct from merging a PR into main. Never rewrite shared/pushed history; arrange a human-owned resolution if necessary. Inspect conflicts semantically with the file owner, preserve both intended changes and rerun affected checks; do not use blanket ours/theirs. Keep local conflicts reviewable and report unresolved business decisions.

## Recommended GitHub protections (human configuration)

Require PRs, at least one other-developer approval, resolved conversations, and required checks; disallow direct/force pushes and deletion of main where supported. Consider dismissing stale approvals after substantive changes. These are recommendations, not settings changed here.

Existing job names: BuildPro CI `Backend`, `Web`, `Mobile`; Identity Persistence `postgres`. Added workflow: AI Setup / `AI configuration`. Confirm exact check contexts in a real PR before selecting required checks. Identity Persistence is path-filtered: use it only where applicable or design an always-reporting gate before making it unconditional, to avoid permanently pending PRs. AI Setup intentionally runs on every PR and main push with no path filter for the same reason.

## Review evidence, reviewer rotation and constrained GitHub plans (Issue #32)

**Scope and authority.** This is a documented team procedure, **not** proof that GitHub branch protection/rulesets are enabled. Only a human maintainer may configure repository rules or merge a PR; plan, access and settings must be checked independently. Source review, AI review, green CI and an issue owner's statement that another developer agreed are **not** a GitHub-recorded non-author `APPROVED` review.

### Required handoff for future changes

1. Identify the author/implementer and a **different human** reviewer in the Issue or PR. In a two-developer team, Ahmad-authored work is reviewed by Alaa; Alaa-authored work by Ahmad. Reassign the reviewer if authorship changes; never self-approve or use automated review as a substitute.
2. Before human merge, require a current-head successful BuildPro CI and applicable additional workflows, no known blocking security/correctness findings, and completed independent human review. Examine actual workflow applicability: path-filtered workflows may be absent and must not be treated as failed or silently required for unrelated changes.
3. Prefer a **GitHub `APPROVED` review submitted by the other developer**, with blocking review discussions resolved. The reviewer must inspect actual diff, scope, authorization/security implications, tests and documented risks; automated validation alone is insufficient.
4. If repository capabilities truly prevent technical enforcement, **do not bypass the team policy**. Before any human merge, place an explicit reviewer-authored comment on the PR identifying reviewed head SHA, review outcome, findings/resolutions and evidence links. A separate human maintainer records a merge decision and confirms exact-head required CI. This is an **auditable manual sign-off**, *not* a GitHub `APPROVED` state, nor a claim of branch protection. If the team requires recorded `APPROVED` rather than comment-based sign-off, keep the PR unmerged until it is submitted.
5. After a code change or new commit, re-evaluate stale review evidence and recheck exact-head CI. Never carry an earlier approval or successful run forward to a different head without explicitly checking relevance and obtaining the review required by policy.
6. Only a human maintainer merges. Verify author/reviewer separation, review evidence, current CI, unresolved blockers and exact head immediately beforehand. The Issue may close only after its own acceptance criteria are recorded; a merged PR does not prove manual UX acceptance.

### Repository enforcement assessment and fallback

At the 2026-11-15 Issue #32 read-only audit, `main` reported `protected: false`. A rulesets read returned HTTP 403 with a GitHub plan-related message; a branch-protection read returned HTTP 403 due to integration permissions. These observations **do not prove** that a human repository administrator has exhausted all permissible alternatives, and no settings were changed.

The maintainer should inspect the current private-repository plan, organization policy and administrator permissions; where available, require PRs, at least one non-author approval, up-to-date checks, resolved conversations and restrictions on direct/force pushes or deletion. Verify enforcement by reading the effective rules, not by assuming a save operation succeeded. If unavailable, record the capability blocker, residual risk, responsible human reviewers, and the manual sign-off procedure above in Issue #32. Do not make the private repository public simply to obtain rulesets.

### Historical merge exceptions

PRs #24 (Projects), #27 (Docker) and #29 (Flutter Catalog) were merged without a GitHub-recorded `APPROVED` submission. `COMMENTED` reviews, retrospective code audits and passing CI must never be relabeled as pre-merge approval. Record independent **post-merge** audits and remediation transparently in Issues #32 and #31. The same rule applies to other historic exceptions discovered later.
