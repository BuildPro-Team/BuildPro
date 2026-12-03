using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "purchase_orders",
                columns: table => new
                {
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rfq_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quotation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    po_number = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    status = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    ordered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_orders", x => x.purchase_order_id);
                    table.CheckConstraint("ck_purchase_orders_id", "uuid_extract_version(purchase_order_id) IS NOT DISTINCT FROM 7");
                    table.CheckConstraint("ck_purchase_orders_number", "po_number ~ '^PO-[0-9A-F]{32}$'");
                    table.CheckConstraint("ck_purchase_orders_status", "status = 'ISSUED'");
                    table.ForeignKey(
                        name: "fk_purchase_orders_quotations",
                        column: x => x.quotation_id,
                        principalTable: "quotations",
                        principalColumn: "quotation_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_orders_rfqs",
                        column: x => x.rfq_id,
                        principalTable: "rfqs",
                        principalColumn: "rfq_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_orders_suppliers",
                        column: x => x.supplier_id,
                        principalTable: "suppliers",
                        principalColumn: "supplier_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_orders_users",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_order_items",
                columns: table => new
                {
                    purchase_order_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quotation_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ordered_quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_order_items", x => x.purchase_order_item_id);
                    table.CheckConstraint("ck_purchase_order_items_id", "uuid_extract_version(purchase_order_item_id) IS NOT DISTINCT FROM 7");
                    table.CheckConstraint("ck_purchase_order_items_price", "unit_price >= 0 AND unit_price < 1000000000000000 AND scale(unit_price) <= 4");
                    table.CheckConstraint("ck_purchase_order_items_quantity", "ordered_quantity > 0 AND ordered_quantity < 1000000000000000 AND scale(ordered_quantity) <= 3");
                    table.ForeignKey(
                        name: "fk_purchase_order_items_orders",
                        column: x => x.purchase_order_id,
                        principalTable: "purchase_orders",
                        principalColumn: "purchase_order_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_purchase_order_items_quotation_items",
                        column: x => x.quotation_item_id,
                        principalTable: "quotation_items",
                        principalColumn: "quotation_item_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_items_quotation_item_id",
                table: "purchase_order_items",
                column: "quotation_item_id");

            migrationBuilder.CreateIndex(
                name: "ux_purchase_order_items_order_quotation_item",
                table: "purchase_order_items",
                columns: new[] { "purchase_order_id", "quotation_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_created_by_user_id",
                table: "purchase_orders",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_rfq_id",
                table: "purchase_orders",
                column: "rfq_id");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_orders_supplier_ordered",
                table: "purchase_orders",
                columns: new[] { "supplier_id", "ordered_at", "purchase_order_id" });

            migrationBuilder.CreateIndex(
                name: "ux_purchase_orders_number",
                table: "purchase_orders",
                column: "po_number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_purchase_orders_quotation",
                table: "purchase_orders",
                column: "quotation_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE public.purchase_orders, public.purchase_order_items IN ACCESS EXCLUSIVE MODE;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM public.purchase_orders)
                        OR EXISTS (SELECT 1 FROM public.purchase_order_items) THEN
                        RAISE EXCEPTION 'Cannot remove purchase orders with retained order history.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "purchase_order_items");

            migrationBuilder.DropTable(
                name: "purchase_orders");
        }
    }
}
