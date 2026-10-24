---
name: feature-planning
description: "Plan an approved BuildPro GitHub Issue before substantial implementation, mapping acceptance criteria to layers, contracts, dependencies and tests; do not implement the plan."
---

# Feature Planning

## Trigger and preconditions

Issue text/acceptance criteria or authenticated read access, baseline and owner; flag missing approval/scope. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Plan contract](../../../PLANS.md)
- [Issue lifecycle and shared ownership](../../../docs/ai/DEVELOPMENT_WORKFLOW.md)
- [Proportional plan format](../../../docs/ai/REPORT_TEMPLATES.md)

## Workflow

1. Retrieve Issue/comments read-only if available. Inspect affected code and authoritative requirements; identify domain rules and missing decisions.
2. Map acceptance criteria to affected modules/layers/files. Describe API/DTOs, schema/migrations, React/Flutter states and authentication dependencies only where relevant.
3. Sequence work with shared-file owners, architectural/data/security impacts, rollback, test strategy and review checkpoints. Mark OPEN questions without choosing their answer.
4. Present a concise plan; persist one proportional plan only for substantial work according to PLANS.md.

## Verification

Every acceptance criterion has an implementation/check path; dependency and policy approval are distinct from technical feasibility.

## Deliverables

Scoped implementation plan, acceptance mapping, affected files, risk/dependency list and review/test gates.

## Safety boundaries

This planning-only workflow does not implement or publish changes or approve proposals. When used within an assigned implementation, hand the plan back to feature-implementation/github-issue-to-pr under the root standing authorization. Never merge Pull Requests, enable auto-merge or push directly to main.
