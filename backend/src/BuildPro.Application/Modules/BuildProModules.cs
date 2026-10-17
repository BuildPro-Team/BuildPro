namespace BuildPro.Application.Modules;

public static class BuildProModules
{
    public static IReadOnlyList<ModuleDescriptor> All { get; } =
    [
        new("identity-organization", "Identity & Organization", "Identity, organizations, roles, and access policies."),
        new("project-task", "Project & Task", "Projects, membership, tasks, and planned material requirements."),
        new("material-supplier-catalog", "Material & Supplier Catalog", "Shared materials and supplier-specific listings."),
        new("material-request-approval", "Material Request & Approval", "Material demand, review, and approval history."),
        new("rfq-sourcing", "RFQ & Sourcing", "Project-scoped RFQs, source provenance, and supplier invitations."),
        new("quotations-awards", "Quotations & Awards", "Supplier offers, confidential comparison, and award orchestration."),
        new("purchase-orders", "Purchase Orders", "Supplier-specific purchase orders derived from eligible quotations."),
        new("delivery-receiving", "Delivery & Receiving", "Shipments, one-time receiving confirmation, and discrepancies."),
        new("messaging-notifications", "Messaging & Notifications", "Authorized contextual communication and user notifications."),
        new("dashboards-reporting", "Dashboards & Reporting", "Authorized read projections over existing business data.")
    ];
}
