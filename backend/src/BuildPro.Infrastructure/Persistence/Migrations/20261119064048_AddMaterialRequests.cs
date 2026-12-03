using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "material_requests",
                columns: table => new
                {
                    material_request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    required_date = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_requests", x => x.material_request_id);
                    table.CheckConstraint("ck_material_requests_id", "material_request_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_material_requests_status", "status IN ('DRAFT', 'PENDING_APPROVAL', 'MODIFICATION_REQUESTED', 'APPROVED', 'REJECTED')");
                    table.ForeignKey(
                        name: "fk_material_requests_projects",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_material_requests_users",
                        column: x => x.requested_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "material_request_items",
                columns: table => new
                {
                    material_request_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    specification = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_request_items", x => x.material_request_item_id);
                    table.CheckConstraint("ck_material_request_items_id", "material_request_item_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_material_request_items_quantity", "requested_quantity > 0 AND requested_quantity < 1000000000000000 AND requested_quantity = round(requested_quantity, 3)");
                    table.CheckConstraint("ck_material_request_items_specification", "specification IS NULL OR (specification = btrim(specification, U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000') AND specification <> '' AND char_length(specification) <= 2000)");
                    table.CheckConstraint("ck_material_request_items_unit", "unit = btrim(unit, U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000') AND unit <> '' AND char_length(unit) <= 32 AND unit !~ U&'[\\0001-\\001F\\007F-\\009F]'");
                    table.ForeignKey(
                        name: "fk_material_request_items_material_requests",
                        column: x => x.material_request_id,
                        principalTable: "material_requests",
                        principalColumn: "material_request_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_material_request_items_materials",
                        column: x => x.material_id,
                        principalTable: "materials",
                        principalColumn: "material_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_material_request_items_material_id",
                table: "material_request_items",
                column: "material_id");

            migrationBuilder.CreateIndex(
                name: "ux_material_request_items_request_material",
                table: "material_request_items",
                columns: new[] { "material_request_id", "material_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_material_requests_project_created_id",
                table: "material_requests",
                columns: new[] { "project_id", "created_at", "material_request_id" });

            migrationBuilder.CreateIndex(
                name: "ix_material_requests_requested_by_user_id",
                table: "material_requests",
                column: "requested_by_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "material_request_items");

            migrationBuilder.DropTable(
                name: "material_requests");
        }
    }
}
