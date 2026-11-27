namespace BuildPro.Domain.Suppliers;

public enum SupplierStatus { Active, Inactive }

public sealed class Supplier
{
    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string CompanyName { get; private set; } = null!;
    public SupplierStatus Status { get; private set; }

    private Supplier() { }

    // The application/persistence layer must independently recheck the current
    // actor, Supplier-organization type, and ownership under its transaction locks.
    public static Supplier Create(Guid organizationId, string companyName)
    {
        if (organizationId == Guid.Empty)
            throw new ArgumentException("An owning organization is required.", nameof(organizationId));

        return new Supplier
        {
            Id = Guid.CreateVersion7(),
            OrganizationId = organizationId,
            CompanyName = SupplierCatalogText.CompanyName(companyName),
            Status = SupplierStatus.Active
        };
    }

    public bool Rename(string companyName)
    {
        var normalized = SupplierCatalogText.CompanyName(companyName);
        if (string.Equals(CompanyName, normalized, StringComparison.Ordinal)) return false;

        CompanyName = normalized;
        return true;
    }

    public bool Activate()
    {
        if (Status == SupplierStatus.Active) return false;
        Status = SupplierStatus.Active;
        return true;
    }

    public bool Deactivate()
    {
        if (Status == SupplierStatus.Inactive) return false;
        Status = SupplierStatus.Inactive;
        return true;
    }
}
