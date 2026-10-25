namespace BuildPro.Domain.Materials;

public sealed class MaterialCategory
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;

    private MaterialCategory() { }

    public static MaterialCategory Create(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new MaterialCategory
        {
            Id = Guid.CreateVersion7(),
            Name = name.Trim()
        };
    }
}
