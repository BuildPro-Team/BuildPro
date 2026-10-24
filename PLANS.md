# Implementation plans

Write a plan for multi-layer features, schema/contract changes, authorization changes, risky refactors, or work with meaningful dependencies. A small documentation/style fix needs only a brief chat plan; do not generate reports for every edit.

Use the Issue body/PR draft or one `docs/ai/plans/<issue>-<name>.md` file when a durable plan is useful; create that directory only when needed. One feature owner maintains the plan, with short dated progress/evidence updates. Plans never approve OPEN business decisions.

## Plan contract

1. Issue, approved scope, acceptance criteria and non-goals; link relevant authority and any conflict/blocker.
2. Baseline, inspected files, dependencies on other features and shared-file ownership.
3. Affected modules/layers/files; architectural boundaries and alternatives only where a decision matters.
4. API/Web/Mobile contracts; compatibility, validation, loading/error/permission states.
5. Database entities/constraints/indexes, migration order and isolated verification; state explicitly when none.
6. Security/tenant/resource implications and required decisions.
7. Ordered implementation steps with acceptance checks and relevant test commands.
8. Rollback: reversible code/config steps, schema forward/backward compatibility and data retention; never assume destructive migration rollback is safe.
9. Review checkpoints: contract/decision readiness before affected coding, migration/security review before integration, evidence/self-review before PR, human review and CI before merge.
10. Progress: completed/pending steps, commands with actual results, deviations and remaining risks.

Use [report examples](docs/ai/REPORT_TEMPLATES.md). Resolve only the dependent blocked step, continue independent authorized work, and keep the plan proportional.
