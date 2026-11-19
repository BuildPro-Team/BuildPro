using BuildPro.Application.Suppliers;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Suppliers;

internal sealed partial class PostgresSupplierCatalogStore
{
    public Task<SupplierResult<SupplierVersion<OwnListing>>> OwnListingAsync(
        SupplierActor actor, Guid listingId, CancellationToken ct) =>
        ReadAsync(actor, SupplierAudience.Owner, async db =>
        {
            var profile = await FindOwnProfileAsync(db, actor, ct);
            if (profile is null) return Missing<SupplierVersion<OwnListing>>();
            var listing = await FindListingAsync(db, profile.Id, listingId, ct);
            return listing is null ? Missing<SupplierVersion<OwnListing>>() : ListingVersion(db, listing);
        }, ct);

    public Task<SupplierResult<SupplierPage<OwnListing>>> OwnListingsAsync(
        SupplierActor actor, SupplierQuery query, CancellationToken ct) =>
        ReadAsync(actor, SupplierAudience.Owner, async db =>
        {
            var profile = await FindOwnProfileAsync(db, actor, ct);
            if (profile is null) return Missing<SupplierPage<OwnListing>>();
            await UseCatalogCollationAsync(db, ct);
            var rows = FilterListings(Listings(db).Where(row => row.SupplierId == profile.Id), query);
            if (query.Search is { } search)
            {
                var pattern = LiteralPattern(search);
                rows = rows.Where(row =>
                    EF.Functions.Like(EF.Functions.Collate(row.Name, CatalogCollation).ToLower(),
                        EF.Functions.Collate(pattern, CatalogCollation).ToLower(), "\\")
                    || row.Sku != null && EF.Functions.Like(EF.Functions.Collate(row.Sku, CatalogCollation).ToLower(),
                        EF.Functions.Collate(pattern, CatalogCollation).ToLower(), "\\"));
            }
            var total = await rows.LongCountAsync(ct);
            var values = await OrderListings(rows).Skip(Offset(query)).Take(query.PageSize)
                .Select(row => new { row.ListingId, row.MaterialId, row.Sku, row.Availability, row.Description })
                .ToListAsync(ct);
            return Page(values.Select(row => new OwnListing(row.ListingId, row.MaterialId, row.Sku,
                SupplierCatalogService.AvailabilityCode(row.Availability), row.Description)).ToArray(), query, total);
        }, ct);

    public Task<SupplierResult<BuyerSupplier>> BuyerProfileAsync(SupplierActor actor, Guid supplierId, CancellationToken ct) =>
        ReadAsync(actor, SupplierAudience.Buyer, async db =>
        {
            var profile = await VisibleSuppliers(db).Where(row => row.Id == supplierId)
                .Select(row => new BuyerSupplier(row.Id, row.CompanyName)).SingleOrDefaultAsync(ct);
            return profile is null ? Missing<BuyerSupplier>() : SupplierResult<BuyerSupplier>.Success(profile);
        }, ct);

    public Task<SupplierResult<SupplierPage<BuyerSupplier>>> DirectoryAsync(
        SupplierActor actor, SupplierQuery query, CancellationToken ct) =>
        ReadAsync(actor, SupplierAudience.Buyer, async db =>
        {
            await UseCatalogCollationAsync(db, ct);
            var suppliers = VisibleSuppliers(db);
            if (query.HasListingFilters)
            {
                var matches = FilterListings(Listings(db), query);
                suppliers = suppliers.Where(supplier => matches.Any(row => row.SupplierId == supplier.Id));
            }
            if (query.Search is { } search)
            {
                var pattern = LiteralPattern(search);
                suppliers = suppliers.Where(row => EF.Functions.Like(
                    EF.Functions.Collate(row.CompanyName, CatalogCollation).ToLower(),
                    EF.Functions.Collate(pattern, CatalogCollation).ToLower(), "\\"));
            }
            var total = await suppliers.LongCountAsync(ct);
            var data = await suppliers.OrderBy(row => EF.Functions.Collate(row.CompanyName, CatalogCollation).ToLower())
                .ThenBy(row => row.Id).Skip(Offset(query)).Take(query.PageSize)
                .Select(row => new BuyerSupplier(row.Id, row.CompanyName)).ToListAsync(ct);
            return Page(data, query, total);
        }, ct);

    public Task<SupplierResult<SupplierPage<BuyerListing>>> BuyerListingsAsync(
        SupplierActor actor, Guid supplierId, SupplierQuery query, CancellationToken ct) =>
        ReadAsync(actor, SupplierAudience.Buyer, async db =>
        {
            if (!await VisibleSuppliers(db).AnyAsync(row => row.Id == supplierId, ct))
                return Missing<SupplierPage<BuyerListing>>();

            await UseCatalogCollationAsync(db, ct);
            var rows = FilterListings(Listings(db).Where(row => row.SupplierId == supplierId), query);
            if (query.Search is { } search)
            {
                var pattern = LiteralPattern(search);
                rows = rows.Where(row => EF.Functions.Like(EF.Functions.Collate(row.Name, CatalogCollation).ToLower(),
                    EF.Functions.Collate(pattern, CatalogCollation).ToLower(), "\\"));
            }
            var total = await rows.LongCountAsync(ct);
            var values = await OrderListings(rows).Skip(Offset(query)).Take(query.PageSize).Select(row =>
                new { row.MaterialId, row.CategoryId, row.CategoryName, row.Name, row.Unit, row.Availability }).ToListAsync(ct);
            return Page(values.Select(row => new BuyerListing(row.MaterialId, row.CategoryId, row.CategoryName,
                row.Name, row.Unit, SupplierCatalogService.AvailabilityCode(row.Availability))).ToArray(), query, total);
        }, ct);

    private static IQueryable<Supplier> VisibleSuppliers(BuildProDbContext db) =>
        from supplier in db.Suppliers.AsNoTracking()
        join organization in db.Organizations on supplier.OrganizationId equals organization.Id
        where supplier.Status == SupplierStatus.Active && organization.Type == OrganizationType.Supplier
            && organization.Status == OrganizationStatus.Active
        select supplier;

    private static IQueryable<ListingRow> Listings(BuildProDbContext db) =>
        from listing in db.SupplierMaterials.AsNoTracking()
        join material in db.Materials on listing.MaterialId equals material.Id
        join category in db.MaterialCategories on material.MaterialCategoryId equals category.Id
        select new ListingRow
        {
            ListingId = listing.Id,
            SupplierId = listing.SupplierId,
            MaterialId = material.Id,
            CategoryId = category.Id,
            CategoryName = category.Name,
            Name = material.Name,
            Unit = material.DefaultUnit,
            Sku = listing.SupplierProductCode,
            Availability = listing.AvailabilityStatus,
            Description = listing.ProductDescription
        };

    private static IQueryable<ListingRow> FilterListings(IQueryable<ListingRow> rows, SupplierQuery query)
    {
        if (query.MaterialId is Guid materialId) rows = rows.Where(row => row.MaterialId == materialId);
        if (query.MaterialCategoryId is Guid categoryId) rows = rows.Where(row => row.CategoryId == categoryId);
        if (query.FilterAvailability) rows = rows.Where(row => row.Availability == query.Availability);
        return rows;
    }

    private static IOrderedQueryable<ListingRow> OrderListings(IQueryable<ListingRow> rows) =>
        rows.OrderBy(row => EF.Functions.Collate(row.Name, CatalogCollation).ToLower()).ThenBy(row => row.ListingId);

    // Npgsql quotes Collate's argument as one identifier. Fix search_path for this
    // transaction so the unqualified name resolves to the catalog collation.
    private static Task UseCatalogCollationAsync(BuildProDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("SET LOCAL search_path = pg_catalog, public", ct);

    private static int Offset(SupplierQuery query) => (query.Page - 1) * query.PageSize;

    private static SupplierResult<SupplierPage<T>> Page<T>(IReadOnlyList<T> data, SupplierQuery query, long total) =>
        SupplierResult<SupplierPage<T>>.Success(new(data,
            new(query.Page, query.PageSize, total, (total + query.PageSize - 1) / query.PageSize)));

    private static string LiteralPattern(string text) => "%" + text.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";

    private sealed class ListingRow
    {
        public Guid ListingId { get; init; }
        public Guid SupplierId { get; init; }
        public Guid MaterialId { get; init; }
        public Guid CategoryId { get; init; }
        public required string CategoryName { get; init; }
        public required string Name { get; init; }
        public required string Unit { get; init; }
        public string? Sku { get; init; }
        public SupplierAvailabilityStatus? Availability { get; init; }
        public string? Description { get; init; }
    }
}
