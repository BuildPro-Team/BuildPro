using BuildPro.Application.Suppliers;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Suppliers;

internal sealed partial class PostgresSupplierCatalogStore
{
    public Task<SupplierResult<SupplierVersion<OwnListing>>> WriteListingAsync(
        SupplierActor actor, SupplierListingWrite command, CancellationToken ct) =>
        WriteAsync(actor, async db =>
        {
            await db.Database.SqlQuery<Guid>($"""
                SELECT supplier_id AS "Value" FROM public.suppliers
                WHERE organization_id = {actor.OrganizationId!.Value} FOR NO KEY UPDATE
                """).ToListAsync(ct);
            var supplier = await FindOwnProfileAsync(db, actor, ct);
            if (supplier is null) return Missing<SupplierVersion<OwnListing>>();

            SupplierMaterial? listing = null;
            if (command.ListingId is Guid listingId)
            {
                await db.Database.SqlQuery<Guid>($"""
                    SELECT supplier_material_id AS "Value" FROM public.supplier_materials
                    WHERE supplier_id = {supplier.Id} AND supplier_material_id = {listingId} FOR UPDATE
                    """).ToListAsync(ct);
                listing = await FindListingAsync(db, supplier.Id, listingId, ct);
                if (listing is null) return Missing<SupplierVersion<OwnListing>>();
            }

            var creating = listing is null;
            var revision = listing is null ? null : ListingVersion(db, listing).Value!.Revision;
            var outcome = SupplierCatalogService.ApplyListing(supplier, listing, command, revision);
            if (outcome.Error is not null) return new(null, outcome.Error);
            var mutation = outcome.Value!;
            listing = mutation.Listing;
            if (!mutation.Changed) return ListingVersion(db, listing);
            if (creating)
            {
                if (!await LockMaterialAsync(db, listing.MaterialId, ct))
                    return SupplierResult<SupplierVersion<OwnListing>>.Fail(SupplierFailure.Validation, "materialId");
                if (await db.SupplierMaterials.AnyAsync(row => row.SupplierId == supplier.Id && row.MaterialId == listing.MaterialId, ct))
                    return SupplierResult<SupplierVersion<OwnListing>>.Fail(SupplierFailure.MaterialExists);
            }

            if (listing.SupplierProductCode is { } productCode &&
                await SkuExistsAsync(db, supplier.Id, listing.Id, productCode, ct))
                return SupplierResult<SupplierVersion<OwnListing>>.Fail(SupplierFailure.SkuExists);

            if (creating) db.SupplierMaterials.Add(listing);
            await db.SaveChangesAsync(ct);
            return ListingVersion(db, listing);
        }, ct);

    private static Task<SupplierMaterial?> FindListingAsync(BuildProDbContext db, Guid supplierId, Guid listingId,
        CancellationToken ct) => db.SupplierMaterials.SingleOrDefaultAsync(
            row => row.SupplierId == supplierId && row.Id == listingId, ct);

    private static Task<bool> SkuExistsAsync(BuildProDbContext db, Guid supplierId, Guid otherThan, string productCode,
        CancellationToken ct) => db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT 1 FROM public.supplier_materials
                WHERE supplier_id = {supplierId} AND supplier_material_id <> {otherThan}
                    AND supplier_product_code IS NOT NULL
                    AND lower(supplier_product_code COLLATE pg_catalog.pg_unicode_fast)
                        = lower({productCode} COLLATE pg_catalog.pg_unicode_fast)
            ) AS "Value"
            """).SingleAsync(ct);

    private static async Task<bool> LockMaterialAsync(BuildProDbContext db, Guid materialId, CancellationToken ct)
    {
        var hint = await MaterialCategoryAsync(db, materialId, ct);
        if (hint is not Guid categoryId) return false;

        var category = await db.Database.SqlQuery<Guid>($"""
            SELECT material_category_id AS "Value" FROM public.material_categories
            WHERE material_category_id = {categoryId} FOR KEY SHARE
            """).ToListAsync(ct);
        if (category.Count == 0) throw new MaterialCategoryChangedException();
        var material = await db.Database.SqlQuery<Guid>($"""
            SELECT material_id AS "Value" FROM public.materials WHERE material_id = {materialId} FOR KEY SHARE
            """).ToListAsync(ct);
        if (material.Count == 0) return false;

        if (await MaterialCategoryAsync(db, materialId, ct) != categoryId)
            throw new MaterialCategoryChangedException();
        return true;
    }

    private static Task<Guid?> MaterialCategoryAsync(BuildProDbContext db, Guid materialId, CancellationToken ct) =>
        db.Materials.Where(row => row.Id == materialId).Select(row => (Guid?)row.MaterialCategoryId).SingleOrDefaultAsync(ct);
}
