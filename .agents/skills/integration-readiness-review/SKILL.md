---
name: integration-readiness-review
description: "Assess whether a completed BuildPro feature can integrate with other modules and both clients after implementation, checking shared contracts, schema, authorization and regression risks."
---

# Integration Readiness Review

## Trigger and preconditions

Feature diff/Issue, main/base revision, dependent module contracts, migration order and actual verification evidence. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Two-developer integration](../../../docs/ai/DEVELOPMENT_WORKFLOW.md)
- [Module contracts](../../../docs/architecture/CONTAINER_AND_COMPONENT_DESIGN.md)
- [Current transport](../../../docs/implementation/API_CONVENTIONS.md)
- [Readiness reporting](../../../docs/ai/REPORT_TEMPLATES.md)

## Workflow

1. Map producer/consumer contracts and dependency order; compare with latest reviewed main and identify simultaneous edits to shared files.
2. Check API/DTO compatibility for Web/Mobile, schema upgrade/backward compatibility, migration sequence/snapshot, and authenticated tenant/resource policies across module boundaries.
3. Review unit/API/PostgreSQL/client regressions and acceptance evidence. Identify incomplete dependencies, OPEN decisions, untested transitions and rollback limits.
4. Return ready/conditional/not-ready with concrete blockers and owners. Prepare handoffs for feature owner, other developer and human reviewer.

## Verification

Evidence must cover integration paths, not only isolated unit success. Recheck affected contracts after conflict resolution or rebasing.

## Deliverables

Read-only readiness assessment, compatibility/regression risks, missing checks and review handoffs.

## Safety boundaries

This review does not implement, mutate schema, rewrite history, approve a PR or resolve business decisions. In an assigned feature workflow, return findings for the authorized feature commit/push/comment/PR handoff; a standalone review does not publish. Never merge Pull Requests, enable auto-merge or push directly to main.
