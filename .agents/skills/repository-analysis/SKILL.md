---
name: repository-analysis
description: "Inspect BuildPro architecture, implemented behavior, dependencies and conventions when onboarding or investigating repository state; read-only, without implementing features."
---

# Repository Analysis

## Trigger and preconditions

A repository/revision and the audit question; inspect branch/status before reads. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Authority and conflict register](../../../docs/ai/SOURCE_OF_TRUTH.md)
- [Local development entry point](../../../README.md)
- [Layered solution](../../../backend/BuildPro.slnx)
- [Web commands and dependencies](../../../web/package.json)
- [Mobile dependencies](../../../mobile/pubspec.yaml)

## Workflow

1. Inventory relevant source, tests, migrations/snapshot, manifests, CI, scripts and environment examples; do not display configuration values or secret stores.
2. Trace the real execution/dependency paths. Separate module labels and proposed docs from executable behavior; note test coverage versus executed evidence.
3. Identify authority, stale references, unresolved decisions and relevant verification commands. Use rg and focused reads rather than copying the repository into the report.

## Verification

Cross-check factual claims with files/symbols and commit; do not run database probes or modify source.

## Deliverables

Concise baseline map, implemented/not-implemented list, dependencies, conflicts, commands and blockers with paths.

## Safety boundaries

Read-only: no edits, tool installation, database access or external mutations.
