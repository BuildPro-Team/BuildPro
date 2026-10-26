namespace BuildPro.Domain.Materials;

public sealed class Material
{
    public const int MaxNameLength = 200;
    public const int MaxDefaultUnitLength = 32;
    public const int MaxSpecificationLength = 2000;

    public Guid Id { get; private set; }
    public Guid MaterialCategoryId { get; private set; }
    public string Name { get; private set; } = null!;
    public string DefaultUnit { get; private set; } = null!;
    public string? Specification { get; private set; }

    private Material() { }

    public static Material Create(Guid materialCategoryId, string name, string defaultUnit, string? specification)
    {
        if (materialCategoryId == Guid.Empty)
        {
            throw new ArgumentException("A material category identifier is required.", nameof(materialCategoryId));
        }

        return new Material
        {
            Id = Guid.CreateVersion7(),
            MaterialCategoryId = materialCategoryId,
            Name = MaterialCatalogText.Required(name, MaxNameLength, nameof(name)),
            DefaultUnit = MaterialCatalogText.Required(defaultUnit, MaxDefaultUnitLength, nameof(defaultUnit), rejectControls: true),
            Specification = MaterialCatalogText.Optional(specification, MaxSpecificationLength, nameof(specification))
        };
    }

    public bool Update(Guid materialCategoryId, string name, string defaultUnit, string? specification)
    {
        if (materialCategoryId == Guid.Empty)
        {
            throw new ArgumentException("A material category identifier is required.", nameof(materialCategoryId));
        }

        var normalizedName = MaterialCatalogText.Required(name, MaxNameLength, nameof(name));
        var normalizedUnit = MaterialCatalogText.Required(defaultUnit, MaxDefaultUnitLength, nameof(defaultUnit), rejectControls: true);
        var normalizedSpecification = MaterialCatalogText.Optional(specification, MaxSpecificationLength, nameof(specification));
        if (MaterialCategoryId == materialCategoryId
            && string.Equals(Name, normalizedName, StringComparison.Ordinal)
            && string.Equals(DefaultUnit, normalizedUnit, StringComparison.Ordinal)
            && string.Equals(Specification, normalizedSpecification, StringComparison.Ordinal))
        {
            return false;
        }

        MaterialCategoryId = materialCategoryId;
        Name = normalizedName;
        DefaultUnit = normalizedUnit;
        Specification = normalizedSpecification;
        return true;
    }
}
