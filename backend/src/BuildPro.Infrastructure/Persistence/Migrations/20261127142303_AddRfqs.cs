using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRfqs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rfqs",
                columns: table => new
                {
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    currency_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    status = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: false),
                    submission_deadline = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfqs", x => x.rfq_id);
                    table.CheckConstraint("ck_rfqs_currency", "currency_code ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_rfqs_deadline", "submission_deadline > created_at");
                    table.CheckConstraint("ck_rfqs_id", "uuid_extract_version(rfq_id) IS NOT DISTINCT FROM 7");
                    table.CheckConstraint("ck_rfqs_status", "status IN ('DRAFT', 'ISSUED', 'CANCELLED')");
                    table.CheckConstraint("ck_rfqs_title", "length(btrim(title)) > 0");
                    table.ForeignKey(
                        name: "fk_rfqs_projects",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfqs_users",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rfq_items",
                columns: table => new
                {
                    rfq_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    required_delivery_date = table.Column<DateOnly>(type: "date", nullable: true),
                    specification = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfq_items", x => x.rfq_item_id);
                    table.CheckConstraint("ck_rfq_items_id", "uuid_extract_version(rfq_item_id) IS NOT DISTINCT FROM 7");
                    table.CheckConstraint("ck_rfq_items_quantity", "requested_quantity > 0 AND requested_quantity < 1000000000000000 AND scale(requested_quantity) <= 3");
                    table.CheckConstraint("ck_rfq_items_unit", "unit = btrim(unit, U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000') AND unit <> '' AND char_length(unit) <= 32 AND unit !~ U&'[\\0001-\\001F\\007F-\\009F]'");
                    table.ForeignKey(
                        name: "fk_rfq_items_materials",
                        column: x => x.material_id,
                        principalTable: "materials",
                        principalColumn: "material_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfq_items_rfqs",
                        column: x => x.rfq_id,
                        principalTable: "rfqs",
                        principalColumn: "rfq_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rfq_suppliers",
                columns: table => new
                {
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invited_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    invitation_status = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfq_suppliers", x => new { x.rfq_id, x.supplier_id });
                    table.CheckConstraint("ck_rfq_suppliers_status", "invitation_status IN ('PENDING', 'INVITED', 'REVOKED')");
                    table.ForeignKey(
                        name: "fk_rfq_suppliers_rfqs",
                        column: x => x.rfq_id,
                        principalTable: "rfqs",
                        principalColumn: "rfq_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfq_suppliers_suppliers",
                        column: x => x.supplier_id,
                        principalTable: "suppliers",
                        principalColumn: "supplier_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rfq_item_sources",
                columns: table => new
                {
                    rfq_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_request_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    allocated_quantity = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rfq_item_sources", x => new { x.rfq_item_id, x.material_request_item_id });
                    table.CheckConstraint("ck_rfq_item_sources_quantity", "allocated_quantity > 0 AND allocated_quantity < 1000000000000000 AND scale(allocated_quantity) <= 3");
                    table.ForeignKey(
                        name: "fk_rfq_item_sources_material_request_items",
                        column: x => x.material_request_item_id,
                        principalTable: "material_request_items",
                        principalColumn: "material_request_item_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rfq_item_sources_rfq_items",
                        column: x => x.rfq_item_id,
                        principalTable: "rfq_items",
                        principalColumn: "rfq_item_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_rfq_item_sources_material_request_item_id",
                table: "rfq_item_sources",
                column: "material_request_item_id");

            migrationBuilder.CreateIndex(
                name: "IX_rfq_items_material_id",
                table: "rfq_items",
                column: "material_id");

            migrationBuilder.CreateIndex(
                name: "IX_rfq_items_rfq_id",
                table: "rfq_items",
                column: "rfq_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfq_suppliers_visibility",
                table: "rfq_suppliers",
                columns: new[] { "supplier_id", "invitation_status", "rfq_id" });

            migrationBuilder.CreateIndex(
                name: "IX_rfqs_created_by_user_id",
                table: "rfqs",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_rfqs_project_listing",
                table: "rfqs",
                columns: new[] { "project_id", "created_at", "rfq_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rfqs_project_status_deadline",
                table: "rfqs",
                columns: new[] { "project_id", "status", "submission_deadline" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE public.rfqs, public.rfq_items, public.rfq_item_sources, public.rfq_suppliers IN ACCESS EXCLUSIVE MODE;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM public.rfqs) THEN
                        RAISE EXCEPTION 'Cannot roll back RFQs while retained RFQ history exists.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "rfq_item_sources");

            migrationBuilder.DropTable(
                name: "rfq_suppliers");

            migrationBuilder.DropTable(
                name: "rfq_items");

            migrationBuilder.DropTable(
                name: "rfqs");
        }
    }
}
