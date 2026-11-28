# Issue #23 Task Management

The [Task contract](../../design/TASK_MANAGEMENT_CONTRACT.md) records the requester’s explicit TM-18 amendment and the retained acceptance gates. The dedicated worktree starts at PR #66 commit `ae1eab9f18ff17b69121e7e337a01170621ea7ab` and owns the API, migration, Project guards, MR-D05, dashboard and client changes for this issue.

1. Use the six-field Task and five-field Task Material Requirement models and the existing exact text, quantity and date conventions. Add one migration after Notifications with a nullable composite Material Request foreign key. Preserve inherited migrations and retained history.
2. Establish fresh actor, organization, Project membership, assignee and ETag checks in the existing lock order. Serialize all Task writes with Project completion and member removal, and material requirement creation with Catalog changes.
3. Expose the nine Task operations from the contract in the existing REST surface. Attach task links to editable Material Request headers only until their first submission. Reuse the current client transports and Project navigation and add Manager and assigned Site Engineer dashboard counts.
4. Verify functional and authorization cases, fresh and populated-upgrade PostgreSQL 18, model parity, client states, and a real trusted HTTPS workflow. Retain native Android, independent technical review, governance and exact-head CI gates. Publish one Draft PR stacked on #66.

[Implementation, verification and Knowledge Pack](../../implementation/TASK_MANAGEMENT_MVP.md).
