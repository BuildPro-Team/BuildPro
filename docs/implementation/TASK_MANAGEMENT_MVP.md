# Task Management MVP

[Issue #23](https://github.com/BuildPro-Team/BuildPro/issues/23) delivers Project Tasks and Catalog-backed Material requirements on the feature branch stacked on [PR #66](https://github.com/BuildPro-Team/BuildPro/pull/66). The [Task contract](../design/TASK_MANAGEMENT_CONTRACT.md) records the requester’s TM-18 amendment and the outstanding review and acceptance gates.

## Use the workflow

Open a Project in either authenticated client and select **Tasks**. Managers can create and assign a Task, set or clear a due date, edit its details, and perform the named state changes. A currently eligible assigned Site Engineer can start or complete their Task and maintain required quantities. Eligible Project members can read historical Tasks and their requirements.

The Task list accepts a status filter and pages by due date with undated Tasks last and UUID as a tie-breaker. The requirement list pages by UUID. Each conditional mutation uses the latest strong resource ETag. Requirements use the existing Material Catalog and fixed, server-snapshotted units. An invalid or stale command returns sanitized ProblemDetails. Reload and review before explicitly retrying.

The existing Material Request draft header accepts an optional same-Project `taskId`. Site Engineers can choose, change or clear the link during the first draft. It remains fixed after first submission, including a return for changes. Task quantities and request quantities are separate. [MR-D05](../design/MATERIAL_REQUEST_CONTRACT.md#6-optional-task-integration-mr-d05)

Manager dashboards include Task counts by state and overdue work across the organization. Site Engineer dashboards count their own Tasks within current Project memberships. A Task is overdue when unfinished and due before today in UTC.

## Backend and API

The [contract routes](../design/TASK_MANAGEMENT_CONTRACT.md#7-proposed-api-and-dto-contract) use the existing HTTPS Web cookie/CSRF and Flutter bearer transports. The Task side adds only the approved six and five business fields. Read DTOs also expose current capabilities and labels for navigation. Completed Projects and Tasks remain readable by currently authorized actors.

- [Task aggregate](../../backend/src/BuildPro.Domain/Tasks/ProjectTask.cs) enforces transitions and freezes completed state.
- [Task store](../../backend/src/BuildPro.Infrastructure/Tasks/PostgresTaskStore.cs) revalidates users, membership, and the Task under the existing Organization → Users → Project → Task → Requirement → Material lock order. Current assignee eligibility is checked for both state changes.
- [Task migration](../../backend/src/BuildPro.Infrastructure/Persistence/Migrations/20261128201659_AddTaskManagement.cs) adds the two Task tables, the nullable composite Request FK, and lookup indexes. Both new resource versions use PostgreSQL's system `xmin`. Downgrades refuse to discard retained Task history.
- Project completion keeps its existing `expectedProjectRevision` request and rejects unfinished tasks with `PROJECT_HAS_UNFINISHED_TASKS` before testing [issued PO fulfillment](../design/PROJECT_MANAGEMENT_CONTRACT.md#completion-eligibility). Removing a member with unfinished assignments returns `PROJECT_MEMBER_ASSIGNED_TASK`. Task writes against a completed Project use the draft technical code `TASK_PROJECT_COMPLETED`.

## Knowledge Pack

**How do Task commands and Project completion avoid a race?** Both acquire the same Project row lock before deciding. A successful Task insertion becomes visible to a waiting completion, and a completed Project prevents a later Task write.

**Who can change Task material planning?** The owning Manager and the currently eligible assigned Site Engineer can add a requirement or update its quantity while the Task is mutable. The Catalog key and unit are immutable.

**How does the Catalog learn that a Material is in use?** The Catalog checks the structurally recognized Task FK while holding the Material update lock. Requirement insertion takes a conflicting key-share lock before reading the default unit and inserting its reference.

**How does the system enforce same-Project request links?** The application checks the Task against the authorized Material Request Project. A composite FK on Task and Project independently constrains the persisted relationship.

**How can you demonstrate the feature?** Have a Manager create a Task assigned to a Site Engineer, then sign in as that engineer and add a known Catalog Material, edit the quantity, and start and complete the Task. Link a draft Material Request and open the Task from the request. Show the resulting Task counts in the dashboard.

## Local evidence

- .NET 10.0.402 Release build passed with zero warnings or errors. All 265 unit tests and 131 focused Task, authentication, Project, Catalog, Material Request and dashboard integration tests passed without skips.
- Dedicated PostgreSQL 18.6 targets passed fresh migration, populated upgrade from Notifications, reapplication, model parity and retained-history downgrade protection. The existing draft Material Request retained its Project and requester and gained a null Task link. The new tables use system-managed `xmin`.
- The integration tests cover current Site Engineer eligibility, cross-tenant and peer access, stale ETags, the Catalog reference guard, the Project-completion race, current state dashboard counts and the MR-D05 freeze after first submission.
- Web lint, 16 Node test files, production build and two Chromium scenarios passed. Lint reported two baseline warnings. Flutter 3.47.7 and Dart 3.13.5 analysis and 37 focused tests passed.
- Trusted Firefox HTTPS verified Manager assignment and Site Engineer requirement creation and quantity edits, start and completion, and draft Material Request linking. The production Flutter bearer client separately passed assignment, requirement and lifecycle commands over trusted HTTPS on the host. The live OpenAPI document showed the nine authorized Task operations, both authentication transports and the required conditional headers.
- Native Android was not run. Independent technical review, the full acceptance matrix, outstanding governance and exact-head required CI remain final acceptance gates.
