using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "material_categories",
                columns: table => new
                {
                    material_category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_categories", x => x.material_category_id);
                    table.CheckConstraint("ck_material_categories_id", "material_category_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_material_categories_name", "name = btrim(name, U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000') AND name <> '' AND char_length(name) <= 100");
                });

            migrationBuilder.CreateTable(
                name: "materials",
                columns: table => new
                {
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    default_unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    specification = table.Column<string>(type: "text", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_materials", x => x.material_id);
                    table.CheckConstraint("ck_materials_default_unit", "default_unit = btrim(default_unit, U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000') AND default_unit <> '' AND char_length(default_unit) <= 32 AND default_unit !~ U&'[\\0001-\\001F\\007F-\\009F]'");
                    table.CheckConstraint("ck_materials_id", "material_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_materials_name", "name = btrim(name, U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000') AND name <> '' AND char_length(name) <= 200");
                    table.CheckConstraint("ck_materials_specification", "specification IS NULL OR (specification = btrim(specification, U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000') AND specification <> '' AND char_length(specification) <= 2000)");
                    table.ForeignKey(
                        name: "fk_materials_material_categories",
                        column: x => x.material_category_id,
                        principalTable: "material_categories",
                        principalColumn: "material_category_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_materials_material_category_id",
                table: "materials",
                column: "material_category_id");

            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX ux_material_categories_name_normalized
                    ON material_categories
                    (lower(btrim(name, U&'\0009\000A\000B\000C\000D\0020\0085\00A0\1680\2000\2001\2002\2003\2004\2005\2006\2007\2008\2009\200A\2028\2029\202F\205F\3000')));
                """);

            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX ux_materials_category_name_normalized
                    ON materials
                    (material_category_id, lower(btrim(name, U&'\0009\000A\000B\000C\000D\0020\0085\00A0\1680\2000\2001\2002\2003\2004\2005\2006\2007\2008\2009\200A\2028\2029\202F\205F\3000')));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "materials");

            migrationBuilder.DropTable(
                name: "material_categories");
        }
    }
}
