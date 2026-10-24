---
name: code-review
description: "Review a completed BuildPro diff or Pull Request against its approved Issue for actionable correctness, security, integrity, authorization, architecture and coverage regressions; read-only."
---

# Code Review

## Trigger and preconditions

Issue/requirements, merge base/full diff including new files, current code and claimed test evidence; inspect scoped instructions. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Authority](../../../docs/ai/SOURCE_OF_TRUTH.md)
- [Focused review outputs](../../../docs/ai/REPORT_TEMPLATES.md)
- [Review expectations](../../../docs/ai/ENGINEERING_STANDARDS.md)

## Workflow

1. Read requirements and actual execution paths beyond changed lines. Prioritize critical correctness, security, data integrity, authorization, architecture, missing tests, maintainability, then UI/API inconsistencies.
2. Use focused domain/migration/API/security/UI reviews only where affected. Check cross-tenant queries, business state guards, compatibility and regression cases rather than relying on test status.
3. Return each actionable finding with severity (P0 critical through P3 low), precise file/line, trigger/failure scenario and correction. Separate uncertainty/questions and unverified evidence from confirmed defects.

## Verification

Validate findings against reachable behavior and approved policy; avoid style-only findings already enforced by tools. No findings is not automatic human approval.

## Deliverables

Ordered actionable findings and short coverage/readiness assessment; explicitly say when no actionable findings were found.

## Safety boundaries

A standalone review does not authorize source edits, commits or pushes. In an assigned feature workflow, meaningful findings/evidence comments on its Issue/PR are authorized; otherwise publish only when requested. Do not approve your own PR. Never merge Pull Requests, enable auto-merge or push directly to main.
