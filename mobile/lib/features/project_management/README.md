# Project Management

Implemented Android-first list/search/filter/sort/page, Manager create/rename/complete, authorized detail, roster/eligible/add/remove and E/P read-only workflows. Backend resource scope is authoritative; Supplier/Admin-only users have no general directory.

- `data`: exact nine DTO/API methods, approved Unicode validation, safe errors, Project/member strong ETags and query limits.
- `application`: cancellable latest-query state and single-flight writes without replay.
- `presentation`: Material 3 phone screens/forms/confirmations and server-driven lists.
- Authentication's `AuthController.request` owns bearer binding/cancellation/401 storage rules. Features never receive credentials or use the public HTTP health service.
- The one root authentication gate owns a disposable private navigation stack. No private persistent cache or offline writes.

See the [Flutter Knowledge Pack](../../../../docs/implementation/PROJECT_MANAGEMENT_FLUTTER.md), [approved API](../../../../docs/architecture/PROJECT_MANAGEMENT_API_CONTRACT.md), [plan](../../../../docs/ai/plans/22-project-management.md), tests under `mobile/test/project_management` and real native test `mobile/integration_test/projects_e2e_test.dart`. Native/CI evidence and human review remain separate gates; PR #24 stays draft and Issue #22 stays open.
