---
name: feature-implementation
description: "Deliver a scoped, approved BuildPro feature across only the layers it needs, after reading its Issue, current implementation and relevant domain decisions."
---

# Feature Implementation

## Trigger and preconditions

Approved task scope/acceptance criteria, current status and dependencies; use feature-planning for substantial changes. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Execution contract](../../../docs/ai/DEVELOPMENT_WORKFLOW.md)
- [Planning threshold](../../../PLANS.md)
- [Engineering and verification](../../../docs/ai/ENGINEERING_STANDARDS.md)
- [Final delivery format](../../../docs/ai/REPORT_TEMPLATES.md)

## Workflow

1. Inspect root/scoped instructions and relevant existing code. Present the affected layers, database/API/client impacts and test plan before edits.
2. Implement Domain → Application → Infrastructure/API → client as appropriate; do not touch a layer merely to follow the sequence. Reuse existing patterns and shared components.
3. Use backend-development, react-frontend-development or flutter-mobile-development only where applicable. Request focused domain/migration/API/security/UI reviews for affected risks.
4. Write meaningful tests, execute safe relevant checks, review the complete/staged task-only diff and map acceptance criteria to evidence.
5. Use github-issue-to-pr to finish the authorized GitHub Issue → Branch → Plan → Implement → Test → Commit → Push → GitHub Comments → Pull Request targeting main workflow: commit task files, normally push the feature branch, post useful related updates and open/update a PR to main without per-step confirmation.

## Verification

Check behavior and negative permissions, isolation, API compatibility and migrations where affected; report skips/blockers without inventing a pass.

## Deliverables

Scoped changes/tests, acceptance evidence, useful GitHub update, PR URL targeting main, final commit SHA and ready-for-review report with limitations.

## Safety boundaries

Preserve unrelated work; no insecure auth bypasses or OPEN decision invention. Assigned features carry standing commit/feature-push/comment/PR authorization; plan-only/review-only scope does not. Never merge Pull Requests, enable auto-merge or push directly to main. Deployment/settings/global changes remain separately authorized.
