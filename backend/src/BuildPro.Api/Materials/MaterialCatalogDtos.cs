using System.Text.Json.Serialization;
using BuildPro.Application.Materials;

namespace BuildPro.Api.Materials;

public sealed record MaterialCategoryResponse(Guid MaterialCategoryId, string Name)
{
    public static MaterialCategoryResponse From(MaterialCategoryView category)
        => new(category.MaterialCategoryId, category.Name);
}

public sealed record MaterialResponse(
    Guid MaterialId,
    Guid MaterialCategoryId,
    string MaterialCategoryName,
    string Name,
    string DefaultUnit,
    string? Specification)
{
    public static MaterialResponse From(MaterialView material) => new(
        material.MaterialId,
        material.MaterialCategoryId,
        material.MaterialCategoryName,
        material.Name,
        material.DefaultUnit,
        material.Specification);
}

public sealed record PageResponse(int Number, int Size, long TotalItems, long TotalPages)
{
    public static PageResponse From(PageMetadata page)
        => new(page.Number, page.Size, page.TotalItems, page.TotalPages);
}

public sealed record PageEnvelope<T>(IReadOnlyList<T> Data, PageResponse Page);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateMaterialCategoryRequest
{
    public string? Name { get; set; }
    public override string ToString() => nameof(CreateMaterialCategoryRequest);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateMaterialRequest
{
    public Guid? MaterialCategoryId { get; set; }
    public string? Name { get; set; }
    public string? DefaultUnit { get; set; }
    public string? Specification { get; set; }
    public override string ToString() => nameof(CreateMaterialRequest);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class PatchMaterialCategoryRequest
{
    private string? _name;
    [JsonIgnore] public bool HasName { get; private set; }
    public string? Name { get => _name; set { HasName = true; _name = value; } }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class PatchMaterialRequest
{
    private Guid? _materialCategoryId;
    private string? _name;
    private string? _defaultUnit;
    private string? _specification;
    [JsonIgnore] public bool HasMaterialCategoryId { get; private set; }
    [JsonIgnore] public bool HasName { get; private set; }
    [JsonIgnore] public bool HasDefaultUnit { get; private set; }
    [JsonIgnore] public bool HasSpecification { get; private set; }
    public Guid? MaterialCategoryId { get => _materialCategoryId; set { HasMaterialCategoryId = true; _materialCategoryId = value; } }
    public string? Name { get => _name; set { HasName = true; _name = value; } }
    public string? DefaultUnit { get => _defaultUnit; set { HasDefaultUnit = true; _defaultUnit = value; } }
    public string? Specification { get => _specification; set { HasSpecification = true; _specification = value; } }
}
