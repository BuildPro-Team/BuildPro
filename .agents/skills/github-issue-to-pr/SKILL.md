---
name: github-issue-to-pr
description: "Complete the authorized BuildPro assigned-feature workflow from Issue through task-only commits, feature-branch push, meaningful GitHub comments and a Pull Request targeting main; never merge."
---

# GitHub Issue to Pull Request

## Trigger and preconditions

Activate when an approved feature is assigned for implementation or the developer requests publication of completed scoped work. Assignment provides standing authorization to commit, push its feature branch, post meaningful related GitHub comments and create/update its PR targeting main. A planning/review-only request does not trigger publication. Read [root boundaries](../../../AGENTS.md) and the [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md); verify actual repository access before writes.

## Required references

- [Execution, branch and ownership rules](../../../docs/ai/DEVELOPMENT_WORKFLOW.md)
- [PR fields](../../../.github/PULL_REQUEST_TEMPLATE.md)
- [Issue inputs](../../../.github/ISSUE_TEMPLATE/feature.yml)
- [Delivery report](../../../docs/ai/REPORT_TEMPLATES.md)

## Workflow

1. Follow **GitHub Issue → Branch → Plan → Implement → Test → Commit → Push → GitHub Comments → Pull Request targeting main**. Retrieve the Issue, acceptance criteria and related comments; an explicit maintenance task may use supplied scope without inventing an Issue.
2. Inspect repository/branch/status/base, unrelated changes, existing task PR and remote feature head. For new branches, follow the task-type naming policy in DEVELOPMENT_WORKFLOW.md: feature/fix with an Issue number, or docs/chore/refactor/test with a short description, independent of the author or AI tool. Give each approved feature its own branch and PR; preserve existing branch names and PRs. Verify target repository and base main; never select main as the push destination.
3. Confirm relevant tests, acceptance evidence, diff review and documented blockers. Stage only task-owned files; inspect the staged diff/allowlist and credential safety. Create one or multiple meaningful Conventional Commits automatically (for example feat(catalog): validate material inputs), preferring logically scoped commits for larger changes. Never combine unrelated features in the same commit or Pull Request.
4. Normally push only the assigned feature branch with an explicit destination ref; no force pushes. If shell credentials are unavailable, use the authenticated GitHub connector for the same scoped commit/tree/feature ref and verify local/remote SHA consistency. Never extract connector credentials or change global auth settings. Report unsupported writes rather than fabricate success.
5. Post meaningful related Issue comments for completed work, decisions, blockers or test evidence before the PR when supported. Avoid repetitive status spam and sensitive data. If the tool supports only PR comments or there is no assigned Issue, include the evidence in the PR and post a useful PR handoff comment after creation; do not misuse PR-only tools on ordinary Issues.
6. Create/update the PR targeting main with Issue linkage, summary, changed scope, architecture/schema/security/API/client impacts, relevant screenshots, actual validation and unresolved risks. Use a draft when incomplete dependencies/checks warrant it. Return PR URL, final SHA and readiness; do not ask again for the assigned publication steps.
7. Address related reviewer feedback with focused commits, safe feature pushes, relevant tests and useful PR updates. Human maintainers alone decide and execute merge after review/CI.

## Verification

Confirm task-only staged/committed files, Conventional Commit, safe feature destination, remote head matching the reported/local SHA, PR head/base and open state, auto-merge absent, meaningful comment result and preserved unrelated modifications. Distinguish account permissions from actual connector/CLI capabilities.

## Deliverables

Published feature branch/commit, meaningful related GitHub update, Pull Request URL targeting main, test evidence and unresolved problems. State failures accurately if any operation is blocked.

## Safety boundaries

Codex must NEVER merge Pull Requests, enable auto-merge, or push directly to main, including API ref/content updates. No force pushes, unrelated Issue/PR edits, secret exposure, repository-setting changes, deployment or global/account modifications. Standing authorization covers assigned-feature publication only and does not approve OPEN business or architecture choices.
