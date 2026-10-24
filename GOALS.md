# BuildPro goals

Deliver traceable construction procurement for buyers and suppliers through a shared backend, Web and Android-first Mobile. [Approved scope](docs/requirements/SCOPE_BASELINE.md) and [use cases](docs/analysis/USE_CASES.md) define product goals, not completed functionality.

## Approved MVP outcomes

- Support the fourteen scoped modules: Project, Task, Material, Supplier Catalog, Material Request, Approval, RFQ, Supplier Quotation, Comparison, Purchase Order, Delivery/Receiving, Messaging, Notifications and Dashboards.
- Serve Manager, Site Engineer, Procurement Officer, Supplier and System Administrator within their approved permissions; identity/organization support enables these modules.
- Demonstrate Project/Task → material demand → Manager approval → RFQ → private quotations → Procurement selection → supplier-specific PO → partial deliveries → Site Engineer receiving, with contextual communication and monitoring.
- Keep both clients meaningful for their target users, sharing contracts and backend business enforcement.

## Constraints and quality

Two developers, university delivery window, maintainable monorepo and modular monolith; locally demonstrable without mandatory paid hosting. Preserve [approved domain rules](docs/design/DECISIONS.md), relational integrity, confidentiality, tenant/resource isolation, usable responsive/accessible interfaces, testability and evidence-based reporting. The logical model has 30 entities; only four Identity entities are persisted at the audited baseline.

## Non-goals without a scope decision

No general ERP, mandatory microservices/cloud, automatic FX conversion, MR revisions, silent receiving corrections, arbitrary status mutation, broad Supplier Project access, offline write/sync, extra persisted security entities, new branding, or assumed Arabic/RTL/iOS delivery. Attachments and exceptional cancellation/admin access need their documented decisions before affected work.

## Completion criteria

Approved use-case acceptance criteria work end-to-end on supported platforms; relevant domain, negative authorization, persistence/concurrency, client and regression tests pass in the intended environment; CI/human review is complete; API/schema/docs agree; remaining limitations are explicit. Passing scaffolding tests alone does not complete the MVP.

For current implementation and unresolved decisions use [source status](docs/ai/SOURCE_OF_TRUTH.md). This setup does not approve unresolved product/architecture choices.
