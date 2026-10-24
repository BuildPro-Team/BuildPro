# Linked Issue

Closes #N (only use a closing keyword when this PR completes the Issue).

## Summary

Problem and resulting behavior; implemented scope and non-goals.

## Changes

Main files/modules and important decisions; link the implementation plan when needed.

## Impact

- Architecture / module boundaries / dependencies:
- Database / migration order / snapshot / upgrade compatibility / rollback limitations (or None):
- Security / authentication / authorization / tenant and Supplier isolation (or None):
- API / DTO compatibility with Web and Mobile (or None):
- Web / Mobile UI and shared components; screenshots/viewports when applicable (or None):

## Verification

| Command / directory / revision | Result / test counts / skips | Evidence or blocker |
| --- | --- | --- |
| Record actual execution | Not run until executed | Sanitized evidence |

Acceptance criteria covered, unrun checks and environment/device limitations:

## Risks and unresolved decisions

Known risks, dependencies, OPEN decisions and follow-up work. Do not mark proposals approved.

## Reviewer checklist

- [ ] Scope matches linked Issue; unrelated work preserved.
- [ ] Architecture, domain D01–D06 and API compatibility reviewed where affected.
- [ ] Server permissions and organization/Project/Supplier boundaries checked where affected.
- [ ] Migration/mappings/designer/snapshot/order and disposable PostgreSQL evidence reviewed where affected.
- [ ] Shared components/tokens, validation, feedback states, accessibility and responsive/mobile behavior reviewed where affected.
- [ ] Tests/results/skips/blockers are accurate; regressions and negative tests covered where relevant.
- [ ] Docs/status/implementation claims updated; no credentials or confidential data introduced.
- [ ] Required CI passed and other-developer review completed; unresolved decisions block only their affected scope.

Assigned implementation tasks authorize task-only commits, feature-branch pushes, meaningful related GitHub comments and PR creation targeting main. Codex must NEVER merge Pull Requests, enable auto-merge or push directly to main; only a human maintainer merges after review and CI. Deployment requires separate authorization.
