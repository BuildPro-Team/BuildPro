using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    public partial class AddSupplierCatalog : Migration
    {
        // Freeze the approved database normalization rules in the migration.
        // They must not change retroactively when runtime validation evolves.
        private const string Trim = "U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000'";
        private const string Controls = "U&'[\\0001-\\001F\\007F-\\009F]'";
        private const string DescriptionControls = "U&'[\\0001-\\0008\\000B-\\001F\\007F-\\009F]'";

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "suppliers",
                columns: table => new
                {
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suppliers", x => x.supplier_id);
                    table.CheckConstraint("ck_suppliers_id",
                        "supplier_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_suppliers_company_name",
                        "company_name = btrim(company_name, " + Trim + ") AND company_name <> '' " +
                        "AND char_length(company_name) <= 200 AND company_name !~ " + Controls);
                    table.CheckConstraint("ck_suppliers_status", "status IN ('ACTIVE', 'INACTIVE')");
                    table.ForeignKey(
                        name: "fk_suppliers_organizations",
                        column: x => x.organization_id,
                        principalTable: "organizations",
                        principalColumn: "organization_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_materials",
                columns: table => new
                {
                    supplier_material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_product_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    availability_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    product_description = table.Column<string>(type: "text", maxLength: 2000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_materials", x => x.supplier_material_id);
                    table.CheckConstraint("ck_supplier_materials_id",
                        "supplier_material_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_supplier_materials_sku",
                        "supplier_product_code IS NULL OR (supplier_product_code = btrim(supplier_product_code, " +
                        Trim + ") AND supplier_product_code <> '' AND char_length(supplier_product_code) <= 64 " +
                        "AND supplier_product_code !~ " + Controls + ")");
                    table.CheckConstraint("ck_supplier_materials_description",
                        "product_description IS NULL OR (product_description = btrim(product_description, " +
                        Trim + ") AND product_description <> '' AND char_length(product_description) <= 2000 " +
                        "AND product_description !~ " + DescriptionControls + ")");
                    table.CheckConstraint("ck_supplier_materials_availability",
                        "availability_status IN ('AVAILABLE', 'UNAVAILABLE')");
                    table.ForeignKey(
                        name: "fk_supplier_materials_suppliers",
                        column: x => x.supplier_id,
                        principalTable: "suppliers",
                        principalColumn: "supplier_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_materials_materials",
                        column: x => x.material_id,
                        principalTable: "materials",
                        principalColumn: "material_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_suppliers_organization_id",
                table: "suppliers",
                column: "organization_id",
                unique: true);
            migrationBuilder.CreateIndex(
                name: "ux_supplier_materials_supplier_material",
                table: "supplier_materials",
                columns: new[] { "supplier_id", "material_id" },
                unique: true);
            migrationBuilder.CreateIndex(
                name: "ix_supplier_materials_material_id",
                table: "supplier_materials",
                column: "material_id");

            // Npgsql does not model this collated expression index in EF metadata.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_supplier_materials_supplier_sku_normalized
                ON public.supplier_materials
                    (supplier_id, lower(supplier_product_code COLLATE pg_catalog.pg_unicode_fast))
                WHERE supplier_product_code IS NOT NULL;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Existing migration upgrade tests move through the historic baseline.
            // Permit an empty-schema rollback only; never remove retained Supplier
            // references or profiles. Take the drop locks before checking for records
            // so a concurrent bootstrap/listing cannot commit between the check and drop.
            // Data-bearing deployments use a forward fix.
            migrationBuilder.Sql("""
                LOCK TABLE public.suppliers, public.supplier_materials IN ACCESS EXCLUSIVE MODE;

                DO $supplier_guard$
                BEGIN
                    IF EXISTS (SELECT 1 FROM public.supplier_materials)
                        OR EXISTS (SELECT 1 FROM public.suppliers) THEN
                        RAISE EXCEPTION 'Supplier Catalog tables contain retained records; use a forward-only fix.';
                    END IF;
                END $supplier_guard$;
                """);
            migrationBuilder.DropTable(name: "supplier_materials");
            migrationBuilder.DropTable(name: "suppliers");
        }
    }
}
