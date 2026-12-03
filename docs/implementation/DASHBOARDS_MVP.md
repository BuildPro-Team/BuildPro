# Dashboards MVP

[Issue #43](https://github.com/BuildPro-Team/BuildPro/issues/43) adds four authenticated dashboards to the Web and Android-first Flutter clients. The feature starts at the verified [PR #65](https://github.com/BuildPro-Team/BuildPro/pull/65) commit. The [approved KPI plan](../ai/plans/43-dashboards.md) defines the role scopes, states and date cutoffs.

## API and operation

Open **Dashboard** in the Web sidebar or from the Flutter account screen. A multi-role account can choose a view. The dashboard shows a bounded preview of work to open in the existing resource screens. Refresh rereads the current snapshot.

`GET /api/v1/dashboard?role=MANAGER` accepts one of `MANAGER`, `PROCUREMENT_OFFICER`, `SITE_ENGINEER` or `SUPPLIER`. The response has the selected `role`, named integer `counts` and a `preview` array of up to five `{id, title}` records. Zero is an observed count. Preview records are Material Requests for Managers, RFQs for Procurement Officers and Suppliers, and deliveries for Site Engineers. Manager and Site Engineer queues show oldest applicable records first. RFQ queues use earliest deadline first. UUID breaks ties throughout.

The endpoint uses HTTPS Web cookies or Mobile bearer sessions and sends `Cache-Control: no-store`. Invalid role or query input returns `400`, an invalid session returns `401`, an ineligible view returns `403`, and unavailable persistence returns `503`. OpenAPI publishes one GET, the required role parameter, both auth schemes and cache headers. There is no migration or new write operation.

## Knowledge Pack

**How do counts stay consistent?** The adapter computes counts and previews from existing workflow rows in one PostgreSQL repeatable-read transaction. It uses one UTC cutoff for deadlines and overdue dates.

**How does a multi-role buyer see the right projects?** The database verifies the exact requested role and current active identity and organization. Procurement and Site Engineer views add current Project membership even when the account also has Manager.

**Which fields determine unfinished work?** A shipment contributes pending receipt work once it is delivered and has an unconfirmed line. An issued order remains in fulfillment until accepted quantities cover every order line.

**What happens when a Supplier loses an invitation or profile access?** RFQ and quotation counts reflect current issued invitations under an active profile. Own issued orders and shipments remain visible according to their existing resource policies.

**What is the graduation demo path?** Open the Manager approval preview, follow the Procurement RFQ into its quotation workflow, open the Site Engineer’s receiving queue and show the Supplier’s own invitations, orders and shipments. The stacked [Issue #23 implementation](TASK_MANAGEMENT_MVP.md) adds Task measures for Managers and assigned Site Engineers.

## Verification

- The pinned .NET 10.0.402 Release build passed with zero warnings or errors. All 258 unit tests and 32 focused API, PostgreSQL, authorization and workflow tests passed with zero skips. Dashboard tests cover both authentication transports, narrow multi-role scopes, membership and account revocation, invitation cancellation, deadline and due-date boundaries, and partial and final receipts.
- On task-owned disposable PostgreSQL 18.6, fresh migration, reapplication on the populated fixture and EF model parity passed. Issue #43 adds no migration.
- Web lint, 15 Node test files, the production build and two Chromium scenarios passed. Lint reported two baseline warnings.
- Flutter 3.47.7 and Dart 3.13.5 analysis and seven focused tests passed.
- Firefox signed in as each dashboard role over trusted HTTPS, read synthetic workflow records through the real API, checked role-specific counts and opened the preview routes. The production Flutter auth and dashboard transport passed a trusted HTTPS host test covering own Supplier data, another Supplier’s excluded orders and shipments, and a denied role request.
- Native Android execution awaits a connected device or usable emulator. Independent human review and exact-head required CI remain separate acceptance gates.
