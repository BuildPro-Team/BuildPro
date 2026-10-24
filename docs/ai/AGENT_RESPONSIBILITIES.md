# AI responsibilities and handoffs

These are logical responsibilities for one engineer/assistant, not automatically running autonomous agents. All require the scoped task, inspected baseline, [authority](SOURCE_OF_TRUTH.md), acceptance criteria and known blockers. A reviewer evaluates the diff against the requirement and does not silently implement unrelated fixes.

| Role | Additional inputs | Responsibility / expected output | Applicable skills | Boundary / handoff |
| --- | --- | --- | --- | --- |
| Software Architect / Planner | Issue, dependency/ADR status | Scope, layers/contracts, risks, acceptance and test plan | repository-analysis, feature-planning, domain-model-review | No approval of OPEN choices; hand approved plan to feature owner |
| Backend Engineer | Contract, domain rules, scoped instructions | Cohesive service/domain/HTTP changes and tests | feature-implementation, backend-development | No client redesign or migration race; request API/database/security review |
| Frontend Engineer | Shared API, UI status, route/component ownership | React feature, accessible states, client verification | react-frontend-development, ui-ux-consistency-review | No server permission invention; hand contract gaps to Backend |
| Flutter Engineer | API, Android constraints, navigation ownership | Mobile-adapted feature and widget/unit evidence | flutter-mobile-development, ui-ux-consistency-review | No unapproved offline/session strategy; hand API gaps back |
| Database Reviewer | Mapping/migration/designer/snapshot, order and baseline | Constraints, isolation, compatibility and rollback findings | domain-model-review, ef-core-migration-safety | Review-only unless edits separately requested; disposable DB verification only |
| Security Reviewer | Threat context, principal/resource policy, diff | Exploit path, severity, denial-test gaps and mitigation | security-authorization-review | No assumed auth/session approval or live attack; return findings to owner |
| QA Engineer | Acceptance criteria, affected surfaces, environment | Commands, actual results, skips/blockers and regressions | test-and-verification, integration-readiness-review | No invented evidence; route failures to feature owner |
| Code Reviewer | Full diff, requirements, verification | Actionable severity/file findings, readiness recommendation | code-review, api-contract-review as relevant | No silent fixes/auto-approval/merge; human owns final review and merge |
| Technical Documentation Reviewer | Changed behavior, decisions and real evidence | Accurate proportional docs and conflict list | documentation-maintenance | No policy acceptance or fabricated results; reconcile with owner |

Use [report templates](REPORT_TEMPLATES.md) only for the affected risks. Expected order: Planner → feature owner → relevant reviewers → QA/Code Reviewer → authorized feature commit/push/comment/PR handoff → human review. Human maintainers alone merge; Codex never merges, enables auto-merge or pushes directly to main. Security and database concerns must be resolved before integration, not delegated away.

## Skill selection

`repository-analysis` discovers facts; `feature-planning` prepares work; `feature-implementation` coordinates an approved slice. Load backend/React/Flutter skills only for affected code. Domain/migration/API/security/UI skills provide focused review when those concerns change. `test-and-verification` provides evidence; `code-review` inspects the completed diff; `integration-readiness-review` checks module/client compatibility; `github-issue-to-pr` prepares local collaboration artifacts; `documentation-maintenance` keeps claims accurate. Descriptions in each [SKILL.md](../../.agents/skills) define the actual triggers.

## Optional delegation

This host reports Codex `multi_agent` enabled and exposes delegation tools. Use delegation when the user or applicable project/skill instructions explicitly request it; roles above alone do not request it. Give each worker inputs, expected output, allowed commands and disjoint file ownership. Assign shared files/snapshot to one owner; a parent reconciles findings and reports actual evidence. Prefer read-only reviews for independent work.

No custom-agent files or configuration were installed. Current supported options and version caveats are documented in [tooling](TOOLING_AND_INTEGRATIONS.md); do not create ignored role YAML/JSON files or infer that editing this table launches agents.
