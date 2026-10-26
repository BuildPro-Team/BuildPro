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
