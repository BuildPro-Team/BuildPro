---
name: domain-model-review
description: "Review changed BuildPro entities, relationships, quantities or workflow transitions against approved domain decisions before accepting domain or schema changes."
---

# Domain Model Review

## Trigger and preconditions

Proposed/current diff, use case and exact requirement; a conceptual model alone is not a migration. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Detailed D01–D06](../../../docs/design/DECISIONS.md)
- [Entity responsibilities](../../../docs/design/DOMAIN_MODEL.md)
- [Cardinalities](../../../docs/design/ENTITY_RELATIONSHIPS.md)
- [Thirty-entity model](../../../docs/design/ERD.puml)
- [Fields and logical types](../../../docs/design/DATA_DICTIONARY.md)
- [Integrity rules](../../../docs/design/DATABASE_RULES_AND_CONSTRAINTS.md)

## Workflow

1. Trace each added/changed field, key and relationship to the approved use case/dictionary/ERD; identify proposed physical details and unresolved peer conflicts.
2. Check same-Project approved sourcing via RFQItemSource only, independent quantity stages, single-Supplier PO and all affected D01–D06 guards.
3. For transitions require a documented actor/state table: D04 approves enforcement, not every enum/edge. Check immutability, transactional allocation and one-time receipt races.
4. List unintended entities/relationships, missing invariants and required tests or explicit design decisions.

## Verification

Cross-check naming/cardinality/fields in all affected artifacts; test evidence is separate from design agreement.

## Deliverables

Read-only findings with source, severity, path/line, failure scenario and required correction/decision.

## Safety boundaries

No invented RFQMaterialRequest, revisions, state vocabulary, approval stages or correction paths; no silent policy approval or source edits.
