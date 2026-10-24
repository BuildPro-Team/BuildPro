---
name: documentation-maintenance
description: "Update BuildPro technical documentation when an implementation, API, approved decision or verified test result makes existing documentation inaccurate."
---

# Documentation Maintenance

## Trigger and preconditions

Actual changed behavior, approved decision record and real evidence; identify authoritative versus historical documents. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Authority and conflicts](../../../docs/ai/SOURCE_OF_TRUTH.md)
- [Proportional reporting](../../../docs/ai/REPORT_TEMPLATES.md)
- [Status/acceptance semantics](../../../docs/architecture/ARCHITECTURE_DECISIONS.md)

## Workflow

1. Locate impacted canonical docs and callers; distinguish desired requirements, proposed choices, current code and historical evidence.
2. Update the smallest authoritative set with explicit status and traceability. Preserve historical decision rationale and link replacements; resolve peer conflicts only through recorded approval.
3. Prefer links over duplicated rules; verify file paths/examples against the repository and test statements against executed results. Keep architecture/UI sign-off and external-reference availability explicit.

## Verification

Read every changed document, check local Markdown links and cross-file consistency; run AI validator if managed configuration/docs changed and git diff --check.

## Deliverables

Accurate proportional documentation diff, conflicts/decisions and validation evidence.

## Safety boundaries

No invented tests, implementation claims, approvals, diagram render evidence or undocumented new architecture. Do not rewrite old run results as current execution.
