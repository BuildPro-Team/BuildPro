# Project Management

Implemented React list/create/detail/rename/complete and Manager member roster/eligible picker/add/remove. Engineers/Procurement have assigned read-only views; Supplier/Admin-only have no directory. Backend scope is authoritative.

- `projectApi.js`: all nine approved APIs through `AuthSession.request`; exact DTOs and resource-bound Project/member ETags.
- `projectValidation.js`: shared local Unicode/scalar/trim and role presentation rules.
- `useProjectRequests.js`: cancellable reads, stale-owner guards and single-flight writes.
- `ProjectWorkspace`/pages/controls: guarded history navigation, loading/empty/error/reconciliation and keyboard confirmations.
- Private data stays in the current auth generation's memory; no automatic business-write replay.

See the [React Knowledge Pack](../../../../docs/implementation/PROJECT_MANAGEMENT_REACT.md), [approved API](../../../../docs/architecture/PROJECT_MANAGEMENT_API_CONTRACT.md) and [plan](../../../../docs/ai/plans/22-project-management.md) for evidence and Flutter handoff. `web/e2e/projects.spec.js` is synthetic UI coverage; `web/e2e/live-projects.mjs` is actual trusted HTTPS/backend verification. Backend, React and Android-first Flutter Project Management are implemented. Step 7.1 audit corrections are implemented with local regression evidence; current-head CI is tracked in [Draft PR #24](https://github.com/BuildPro-Team/BuildPro/pull/24). Independent human review is pending; PR #24 remains Draft, Issue #22 Open, and no merge has been performed. [Flutter Knowledge Pack](../../../../docs/implementation/PROJECT_MANAGEMENT_FLUTTER.md).
