namespace BuildPro.Domain.Suppliers;

public enum SupplierAvailabilityStatus { Available, Unavailable }

public sealed class SupplierMaterial
{
    public Guid Id { get; private set; }
    public Guid SupplierId { get; private set; }
    public Guid MaterialId { get; private set; }
    public string? SupplierProductCode { get; private set; }
    public SupplierAvailabilityStatus? AvailabilityStatus { get; private set; }
    public string? ProductDescription { get; private set; }

    private SupplierMaterial() { }

    // Current Supplier eligibility/profile state, referenced Material existence,
    // and uniqueness are enforced in the application and PostgreSQL transaction.
    public static SupplierMaterial Create(
        Guid supplierId,
        Guid materialId,
        string? supplierProductCode,
        SupplierAvailabilityStatus? availabilityStatus,
        string? productDescription)
    {
        if (supplierId == Guid.Empty)
            throw new ArgumentException("A supplier identifier is required.", nameof(supplierId));
        if (materialId == Guid.Empty)
            throw new ArgumentException("A global Material identifier is required.", nameof(materialId));

        ValidateAvailability(availabilityStatus);
        var code = SupplierCatalogText.Sku(supplierProductCode);
        var description = SupplierCatalogText.Description(productDescription);

        return new SupplierMaterial
        {
            Id = Guid.CreateVersion7(),
            SupplierId = supplierId,
            MaterialId = materialId,
            SupplierProductCode = code,
            AvailabilityStatus = availabilityStatus,
            ProductDescription = description
        };
    }

    // Application PATCH semantics resolve omitted fields against the stored row
    // before calling this method. Passing null here means clearing a nullable field.
    public bool UpdateMetadata(
        string? supplierProductCode,
        SupplierAvailabilityStatus? availabilityStatus,
        string? productDescription)
    {
        ValidateAvailability(availabilityStatus);
        var code = SupplierCatalogText.Sku(supplierProductCode);
        var description = SupplierCatalogText.Description(productDescription);

        if (string.Equals(SupplierProductCode, code, StringComparison.Ordinal)
            && AvailabilityStatus == availabilityStatus
            && string.Equals(ProductDescription, description, StringComparison.Ordinal))
            return false;

        SupplierProductCode = code;
        AvailabilityStatus = availabilityStatus;
        ProductDescription = description;
        return true;
    }

    private static void ValidateAvailability(SupplierAvailabilityStatus? availability)
    {
        if (availability is { } value && !Enum.IsDefined(value))
            throw new ArgumentOutOfRangeException(nameof(availability));
    }
}
