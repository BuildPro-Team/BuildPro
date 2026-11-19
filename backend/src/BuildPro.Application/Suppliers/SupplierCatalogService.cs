using BuildPro.Domain.Suppliers;

namespace BuildPro.Application.Suppliers;

public static class SupplierCatalogService
{
    public static OwnSupplier Profile(Supplier supplier) =>
        new(supplier.Id, supplier.CompanyName, supplier.Status == SupplierStatus.Active ? "ACTIVE" : "INACTIVE");

    public static OwnListing Listing(SupplierMaterial listing) => new(listing.Id, listing.MaterialId,
        listing.SupplierProductCode, AvailabilityCode(listing.AvailabilityStatus), listing.ProductDescription);

    public static string? AvailabilityCode(SupplierAvailabilityStatus? value) => value switch
    {
        SupplierAvailabilityStatus.Available => "AVAILABLE",
        SupplierAvailabilityStatus.Unavailable => "UNAVAILABLE",
        _ => null
    };

    public static bool TryAvailability(string? value, out SupplierAvailabilityStatus? availability)
    {
        availability = value switch
        {
            "AVAILABLE" => SupplierAvailabilityStatus.Available,
            "UNAVAILABLE" => SupplierAvailabilityStatus.Unavailable,
            _ => null
        };
        return value is null || availability.HasValue;
    }

    public static SupplierResult<Supplier> CreateProfile(Guid organizationId, string? companyName)
    {
        try
        {
            return SupplierResult<Supplier>.Success(Supplier.Create(organizationId, companyName!));
        }
        catch (ArgumentException)
        {
            return SupplierResult<Supplier>.Fail(SupplierFailure.Validation, "companyName");
        }
    }

    public static SupplierResult<bool> ApplyProfile(Supplier profile, SupplierProfileWrite command, string revision)
    {
        var lifecycle = command.Operation is SupplierProfileOperation.Activate or SupplierProfileOperation.Deactivate;
        if (CheckRevision(command.Condition, revision, lifecycle) is { } error) return new(false, error);
        try
        {
            var changed = command.Operation switch
            {
                SupplierProfileOperation.Rename => profile.Rename(command.CompanyName!),
                SupplierProfileOperation.Activate => profile.Activate(),
                SupplierProfileOperation.Deactivate => profile.Deactivate(),
                _ => throw new InvalidOperationException("Unsupported Supplier profile operation.")
            };
            return SupplierResult<bool>.Success(changed);
        }
        catch (ArgumentException)
        {
            return SupplierResult<bool>.Fail(SupplierFailure.Validation, "companyName");
        }
    }

    public static SupplierResult<SupplierListingMutation> ApplyListing(Supplier supplier, SupplierMaterial? listing,
        SupplierListingWrite command, string? revision)
    {
        if (supplier.Status != SupplierStatus.Active)
            return SupplierResult<SupplierListingMutation>.Fail(SupplierFailure.Inactive);
        if (listing is not null && CheckRevision(command.Condition, revision!) is { } error) return new(null, error);

        var rawAvailability = command.Availability.Apply(AvailabilityCode(listing?.AvailabilityStatus));
        if (!TryAvailability(rawAvailability, out var availability))
            return SupplierResult<SupplierListingMutation>.Fail(SupplierFailure.Validation, "availabilityStatus");

        try
        {
            var sku = command.Sku.Apply(listing?.SupplierProductCode);
            var description = command.Description.Apply(listing?.ProductDescription);
            if (listing is null)
            {
                var added = SupplierMaterial.Create(supplier.Id, command.MaterialId.GetValueOrDefault(),
                    sku, availability, description);
                return SupplierResult<SupplierListingMutation>.Success(new(added, true));
            }
            return SupplierResult<SupplierListingMutation>.Success(new(listing,
                listing.UpdateMetadata(sku, availability, description)));
        }
        catch (ArgumentException exception)
        {
            return SupplierResult<SupplierListingMutation>.Fail(SupplierFailure.Validation, ValidationField(exception));
        }
    }

    private static SupplierError? CheckRevision(SupplierCondition condition, string current, bool lifecycle = false)
    {
        if (condition.Error is not null) return condition.Error;
        if (!SupplierRevision.Matches(condition.Revision, current))
            return new(lifecycle ? SupplierFailure.StaleLifecycle : SupplierFailure.StalePatch);
        return null;
    }

    private static string ValidationField(ArgumentException exception) => exception.ParamName switch
    {
        "supplierProductCode" => "supplierProductCode",
        "productDescription" => "productDescription",
        "availabilityStatus" => "availabilityStatus",
        _ => "materialId"
    };
}

public sealed record SupplierListingMutation(SupplierMaterial Listing, bool Changed);
