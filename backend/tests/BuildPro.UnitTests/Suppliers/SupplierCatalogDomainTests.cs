using BuildPro.Domain.Suppliers;

namespace BuildPro.UnitTests.Suppliers;

public sealed class SupplierCatalogDomainTests
{
    [Fact]
    public void Supplier_bootstraps_active_and_uses_immutable_organization_identity()
    {
        var organizationId = Guid.CreateVersion7();
        var supplier = Supplier.Create(organizationId, "  Steel Works  ");

        Assert.Equal(7, supplier.Id.Version);
        Assert.Equal(organizationId, supplier.OrganizationId);
        Assert.Equal("Steel Works", supplier.CompanyName);
        Assert.Equal(SupplierStatus.Active, supplier.Status);
        Assert.Throws<ArgumentException>(() => Supplier.Create(Guid.Empty, "Name"));
    }

    [Fact]
    public void Supplier_rename_is_normalized_idempotent_and_atomic()
    {
        var supplier = Supplier.Create(Guid.CreateVersion7(), "Steel");
        Assert.False(supplier.Rename("  Steel  "));
        Assert.True(supplier.Rename("Concrete"));
        Assert.Throws<ArgumentException>(() => supplier.Rename("Bad\u0000Name"));
        Assert.Equal("Concrete", supplier.CompanyName);
    }

    [Fact]
    public void Supplier_activation_and_deactivation_are_idempotent()
    {
        var supplier = Supplier.Create(Guid.CreateVersion7(), "Steel");
        Assert.False(supplier.Activate());
        Assert.True(supplier.Deactivate());
        Assert.False(supplier.Deactivate());
        Assert.True(supplier.Activate());
        Assert.Equal(SupplierStatus.Active, supplier.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Bad\tName")]
    [InlineData("Bad\u0085Name")]
    public void Supplier_rejects_invalid_company_names(string value)
        => Assert.ThrowsAny<ArgumentException>(() => Supplier.Create(Guid.CreateVersion7(), value));

    [Fact]
    public void Company_name_limit_counts_unicode_scalars()
    {
        var allowed = string.Concat(Enumerable.Repeat("😀", 200));
        Assert.Equal(allowed, Supplier.Create(Guid.CreateVersion7(), allowed).CompanyName);
        Assert.Throws<ArgumentException>(() => Supplier.Create(Guid.CreateVersion7(), allowed + "😀"));
    }

    [Fact]
    public void Listing_has_immutable_supplier_and_material_associations()
    {
        var supplierId = Guid.CreateVersion7();
        var materialId = Guid.CreateVersion7();
        var listing = SupplierMaterial.Create(supplierId, materialId, " SKU-1 ", null, " Desc ");

        Assert.Equal(7, listing.Id.Version);
        Assert.Equal(supplierId, listing.SupplierId);
        Assert.Equal(materialId, listing.MaterialId);
        Assert.Equal("SKU-1", listing.SupplierProductCode);
        Assert.Equal("Desc", listing.ProductDescription);
        Assert.Null(listing.AvailabilityStatus);
        Assert.Throws<ArgumentException>(() => SupplierMaterial.Create(Guid.Empty, materialId, null, null, null));
        Assert.Throws<ArgumentException>(() => SupplierMaterial.Create(supplierId, Guid.Empty, null, null, null));
    }

    [Fact]
    public void Listing_supports_nullable_availability_and_safe_metadata_noop()
    {
        var listing = SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), null,
            SupplierAvailabilityStatus.Available, null);

        Assert.False(listing.UpdateMetadata(null, SupplierAvailabilityStatus.Available, ""));
        Assert.True(listing.UpdateMetadata(" a ", SupplierAvailabilityStatus.Unavailable, " Hello\nWorld "));
        Assert.Equal("a", listing.SupplierProductCode);
        Assert.Equal(SupplierAvailabilityStatus.Unavailable, listing.AvailabilityStatus);
        Assert.Equal("Hello\nWorld", listing.ProductDescription);
        Assert.True(listing.UpdateMetadata(null, null, null));
        Assert.Null(listing.AvailabilityStatus);
        Assert.Null(listing.SupplierProductCode);
    }

    [Theory]
    [InlineData("a\tb")]
    [InlineData("a\nb")]
    [InlineData("a\0b")]
    [InlineData("a\u0085b")]
    public void Listing_rejects_invalid_sku(string code)
        => Assert.ThrowsAny<ArgumentException>(() =>
            SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), code, null, null));

    [Fact]
    public void Listing_field_limits_count_unicode_scalars()
    {
        var sku = string.Concat(Enumerable.Repeat("😀", 64));
        var description = string.Concat(Enumerable.Repeat("😀", 2000));
        var listing = SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), sku, null, description);
        Assert.Equal(sku, listing.SupplierProductCode);
        Assert.Equal(description, listing.ProductDescription);

        Assert.Throws<ArgumentException>(() =>
            SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), sku + "a", null, null));
        Assert.Throws<ArgumentException>(() =>
            SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), null, null, description + "a"));
    }

    [Fact]
    public void Metadata_update_validates_every_field_before_mutating()
    {
        var listing = SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(),
            "old", SupplierAvailabilityStatus.Available, "old");
        Assert.Throws<ArgumentException>(() =>
            listing.UpdateMetadata("new", SupplierAvailabilityStatus.Unavailable, "bad\u0000description"));

        Assert.Equal("old", listing.SupplierProductCode);
        Assert.Equal(SupplierAvailabilityStatus.Available, listing.AvailabilityStatus);
        Assert.Equal("old", listing.ProductDescription);
    }

    [Fact]
    public void Domain_rejects_unpaired_utf16_surrogates_created_at_runtime()
    {
        // An invalid surrogate encoded in xUnit InlineData metadata may be replaced
        // with U+FFFD before the test executes; construct it at runtime instead.
        var unpaired = new string((char)0xD800, 1);
        Assert.Throws<ArgumentException>(() =>
            Supplier.Create(Guid.CreateVersion7(), "Bad" + unpaired + "Name"));
        Assert.Throws<ArgumentException>(() =>
            SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(),
                "a" + unpaired + "b", null, null));
        Assert.Throws<ArgumentException>(() =>
            SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(),
                null, null, "a" + unpaired + "b"));
    }

    [Fact]
    public void Undefined_availability_is_rejected_on_create_and_update()
    {
        var invalid = (SupplierAvailabilityStatus)99;
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), null, invalid, null));
        var listing = SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), null, null, null);
        Assert.Throws<ArgumentOutOfRangeException>(() => listing.UpdateMetadata(null, invalid, null));
        Assert.Null(listing.AvailabilityStatus);
    }

    [Fact]
    public void Description_allows_lf_and_tab_but_rejects_other_controls()
    {
        var listing = SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(),
            null, null, "line one\n\tline two");
        Assert.Equal("line one\n\tline two", listing.ProductDescription);
        Assert.ThrowsAny<ArgumentException>(() =>
            SupplierMaterial.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), null, null, "line one\rline two"));
    }
}
