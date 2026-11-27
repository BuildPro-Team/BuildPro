using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierQuotations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "quotations",
                columns: table => new
                {
                    quotation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: false),
                    payment_terms = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    submitted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quotations", x => x.quotation_id);
                    table.CheckConstraint("ck_quotations_id", "uuid_extract_version(quotation_id) IS NOT DISTINCT FROM 7");
                    table.CheckConstraint("ck_quotations_lifecycle", "(status = 'DRAFT' AND submitted_at IS NULL) OR (status = 'SUBMITTED' AND submitted_at IS NOT NULL AND submitted_at >= created_at)");
                    table.ForeignKey(
                        name: "fk_quotations_rfq_suppliers",
                        columns: x => new { x.rfq_id, x.supplier_id },
                        principalTable: "rfq_suppliers",
                        principalColumns: new[] { "rfq_id", "supplier_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quotation_items",
                columns: table => new
                {
                    quotation_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quotation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    offered_quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric", nullable: false),
                    estimated_delivery_days = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quotation_items", x => x.quotation_item_id);
                    table.CheckConstraint("ck_quotation_items_days", "estimated_delivery_days >= 0");
                    table.CheckConstraint("ck_quotation_items_id", "uuid_extract_version(quotation_item_id) IS NOT DISTINCT FROM 7");
                    table.CheckConstraint("ck_quotation_items_price", "unit_price >= 0 AND unit_price < 1000000000000000 AND scale(unit_price) <= 4");
                    table.CheckConstraint("ck_quotation_items_quantity", "offered_quantity > 0 AND offered_quantity < 1000000000000000 AND scale(offered_quantity) <= 3");
                    table.ForeignKey(
                        name: "fk_quotation_items_quotations",
                        column: x => x.quotation_id,
                        principalTable: "quotations",
                        principalColumn: "quotation_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quotation_items_rfq_items",
                        column: x => x.rfq_item_id,
                        principalTable: "rfq_items",
                        principalColumn: "rfq_item_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_quotation_items_rfq_item_id",
                table: "quotation_items",
                column: "rfq_item_id");

            migrationBuilder.CreateIndex(
                name: "ux_quotation_items_quotation_rfq_item",
                table: "quotation_items",
                columns: new[] { "quotation_id", "rfq_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quotations_buyer_listing",
                table: "quotations",
                columns: new[] { "rfq_id", "status", "submitted_at", "quotation_id" });

            migrationBuilder.CreateIndex(
                name: "ux_quotations_rfq_supplier",
                table: "quotations",
                columns: new[] { "rfq_id", "supplier_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE public.quotations, public.quotation_items IN ACCESS EXCLUSIVE MODE;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM public.quotations) THEN
                        RAISE EXCEPTION 'Cannot roll back Supplier Quotations while retained quotes exist.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "quotation_items");

            migrationBuilder.DropTable(
                name: "quotations");
        }
    }
}
