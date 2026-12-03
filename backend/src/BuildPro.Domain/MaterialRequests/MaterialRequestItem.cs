using BuildPro.Domain.Materials;

namespace BuildPro.Domain.MaterialRequests;

public sealed class MaterialRequestItem
{
    public Guid Id { get; private set; }
    public Guid MaterialRequestId { get; private set; }
    public Guid MaterialId { get; private set; }
    public decimal RequestedQuantity { get; private set; }
    // Server snapshot of Material.DefaultUnit at creation (MR-D03); immutable afterwards.
    public string Unit { get; private set; } = null!;
    public string? Specification { get; private set; }

    private MaterialRequestItem() { }

    internal static MaterialRequestItem Create(Guid requestId, Material material, RequestedQuantity quantity, string? specification) => new()
    {
        Id = Guid.CreateVersion7(),
        MaterialRequestId = requestId,
        MaterialId = material.Id,
        RequestedQuantity = Valid(quantity),
        Unit = material.DefaultUnit,
        Specification = NormalizeSpecification(specification)
    };

    internal bool Change(RequestedQuantity? quantity, bool changeSpecification, string? specification)
    {
        var changed = false;
        if (quantity is { } value && value.Value != RequestedQuantity)   // numeric equality: "1" == "1.000" is a no-op
        {
            RequestedQuantity = Valid(value);
            changed = true;
        }
        if (changeSpecification)
        {
            var normalized = NormalizeSpecification(specification);
            if (!string.Equals(normalized, Specification, StringComparison.Ordinal))
            {
                Specification = normalized;
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>Same approved policy as Catalog Material.Specification (proposed for Material Requests).</summary>
    public static string? NormalizeSpecification(string? value) =>
        MaterialCatalogText.Optional(value, Material.MaxSpecificationLength, "specification");

    private static decimal Valid(RequestedQuantity quantity) =>
        quantity.Value > 0 ? quantity.Value : throw new ArgumentException("A positive quantity is required.", nameof(quantity));
}
