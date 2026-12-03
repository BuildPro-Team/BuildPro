using BuildPro.Domain.Suppliers;

namespace BuildPro.Application.Suppliers;

public enum SupplierAudience { Owner, Buyer }

public readonly record struct SupplierActor(Guid UserId, Guid? OrganizationId);
public sealed record OwnSupplier(Guid SupplierId, string CompanyName, string Status);
public sealed record OwnListing(Guid SupplierMaterialId, Guid MaterialId, string? SupplierProductCode,
    string? AvailabilityStatus, string? ProductDescription);
public sealed record BuyerSupplier(Guid SupplierId, string CompanyName);
public sealed record BuyerListing(Guid MaterialId, Guid MaterialCategoryId, string MaterialCategoryName,
    string Name, string DefaultUnit, string? AvailabilityStatus);
public sealed record SupplierPageMetadata(int Number, int Size, long TotalItems, long TotalPages);
public sealed record SupplierPage<T>(IReadOnlyList<T> Data, SupplierPageMetadata Page);
public sealed record SupplierVersion<T>(T Value, string Revision);
public sealed record SupplierQuery(string? Search, int Page, int PageSize, Guid? MaterialId,
    Guid? MaterialCategoryId, bool FilterAvailability, SupplierAvailabilityStatus? Availability)
{
    public bool HasListingFilters => MaterialId.HasValue || MaterialCategoryId.HasValue || FilterAvailability;
}

public enum SupplierFailure
{
    Denied, Missing, InvalidRequest, Inactive, MissingPrecondition, StalePatch, StaleLifecycle,
    Validation, ProfileExists, MaterialExists, SkuExists, Unavailable
}

public sealed record SupplierError(SupplierFailure Kind, string? Field = null);
public sealed record SupplierResult<T>(T? Value, SupplierError? Error)
{
    public static SupplierResult<T> Success(T value) => new(value, null);
    public static SupplierResult<T> Fail(SupplierFailure failure, string? field = null)
        => new(default, new(failure, field));
}

public readonly record struct SupplierField<T>(bool Present, T Value)
{
    public T Apply(T existing) => Present ? Value : existing;
}

public enum SupplierProfileOperation { Create, Rename, Activate, Deactivate }

public sealed record SupplierProfileWrite(SupplierProfileOperation Operation, string? CompanyName,
    SupplierCondition Condition);

public sealed record SupplierListingWrite(Guid? ListingId, Guid? MaterialId,
    SupplierField<string?> Sku, SupplierField<string?> Availability,
    SupplierField<string?> Description, SupplierCondition Condition);

public readonly record struct SupplierCondition(string? Revision, SupplierError? Error);

public interface ISupplierCatalogStore
{
    Task<SupplierResult<bool>> CheckAccessAsync(SupplierActor actor, SupplierAudience audience, CancellationToken ct);
    Task<SupplierResult<SupplierVersion<OwnSupplier>>> OwnProfileAsync(SupplierActor actor, CancellationToken ct);
    Task<SupplierResult<SupplierVersion<OwnSupplier>>> WriteProfileAsync(SupplierActor actor, SupplierProfileWrite command, CancellationToken ct);
    Task<SupplierResult<SupplierPage<OwnListing>>> OwnListingsAsync(SupplierActor actor, SupplierQuery query, CancellationToken ct);
    Task<SupplierResult<SupplierVersion<OwnListing>>> OwnListingAsync(SupplierActor actor, Guid listingId, CancellationToken ct);
    Task<SupplierResult<SupplierVersion<OwnListing>>> WriteListingAsync(SupplierActor actor, SupplierListingWrite command, CancellationToken ct);
    Task<SupplierResult<SupplierPage<BuyerSupplier>>> DirectoryAsync(SupplierActor actor, SupplierQuery query, CancellationToken ct);
    Task<SupplierResult<BuyerSupplier>> BuyerProfileAsync(SupplierActor actor, Guid supplierId, CancellationToken ct);
    Task<SupplierResult<SupplierPage<BuyerListing>>> BuyerListingsAsync(SupplierActor actor, Guid supplierId, SupplierQuery query, CancellationToken ct);
}
