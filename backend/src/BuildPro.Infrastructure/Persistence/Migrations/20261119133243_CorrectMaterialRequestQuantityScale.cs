using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// F54-01 (forward-only): replaces the numeric-equality scale check, which accepted '1.0000'
    /// because 1.0000 = round(1.0000, 3), with an exact scale(...) &lt;= 3 check. The migration runs in
    /// one transaction and ADD CONSTRAINT validates every existing row, so a database holding a
    /// violating quantity fails here and keeps the original constraint; no data is rewritten.
    /// </summary>
    public partial class CorrectMaterialRequestQuantityScale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_material_request_items_quantity",
                table: "material_request_items");

            migrationBuilder.AddCheckConstraint(
                name: "ck_material_request_items_quantity",
                table: "material_request_items",
                sql: "requested_quantity > 0 AND requested_quantity < 1000000000000000 AND scale(requested_quantity) <= 3");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_material_request_items_quantity",
                table: "material_request_items");

            migrationBuilder.AddCheckConstraint(
                name: "ck_material_request_items_quantity",
                table: "material_request_items",
                sql: "requested_quantity > 0 AND requested_quantity < 1000000000000000 AND requested_quantity = round(requested_quantity, 3)");
        }
    }
}
