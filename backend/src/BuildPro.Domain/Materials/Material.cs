namespace BuildPro.Domain.Materials;

public sealed class Material
{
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

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultUnit);

        return new Material
        {
            Id = Guid.CreateVersion7(),
            MaterialCategoryId = materialCategoryId,
            Name = name.Trim(),
            DefaultUnit = defaultUnit.Trim(),
            Specification = specification
        };
    }
}
