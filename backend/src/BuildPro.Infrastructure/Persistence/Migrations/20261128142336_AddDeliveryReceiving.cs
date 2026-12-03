using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryReceiving : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "deliveries",
                columns: table => new
                {
                    delivery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    expected_delivery_date = table.Column<DateOnly>(type: "date", nullable: true),
                    dispatched_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deliveries", x => x.delivery_id);
                    table.CheckConstraint("ck_deliveries_id", "uuid_extract_version(delivery_id) IS NOT DISTINCT FROM 7");
                    table.CheckConstraint("ck_deliveries_status_dates", "(status = 'PREPARING' AND dispatched_at IS NULL AND delivered_at IS NULL) OR\n(status = 'DISPATCHED' AND dispatched_at IS NOT NULL AND delivered_at IS NULL) OR\n(status = 'DELIVERED' AND dispatched_at IS NOT NULL AND delivered_at IS NOT NULL AND delivered_at >= dispatched_at)");
                    table.ForeignKey(
                        name: "fk_deliveries_purchase_orders",
                        column: x => x.purchase_order_id,
                        principalTable: "purchase_orders",
                        principalColumn: "purchase_order_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "delivery_items",
                columns: table => new
                {
                    delivery_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delivery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shipped_quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    received_quantity = table.Column<decimal>(type: "numeric", nullable: true),
                    accepted_quantity = table.Column<decimal>(type: "numeric", nullable: true),
                    received_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_delivery_items", x => x.delivery_item_id);
                    table.CheckConstraint("ck_delivery_items_id", "uuid_extract_version(delivery_item_id) IS NOT DISTINCT FROM 7");
                    table.CheckConstraint("ck_delivery_items_receipt", "(received_at IS NULL AND received_by_user_id IS NULL AND received_quantity IS NULL AND accepted_quantity IS NULL) OR\n(received_at IS NOT NULL AND received_by_user_id IS NOT NULL AND received_quantity IS NOT NULL\n AND accepted_quantity IS NOT NULL AND received_quantity >= 0 AND received_quantity < 1000000000000000\n AND accepted_quantity >= 0 AND accepted_quantity <= least(received_quantity, shipped_quantity)\n AND scale(received_quantity) <= 3 AND scale(accepted_quantity) <= 3)");
                    table.CheckConstraint("ck_delivery_items_shipped", "shipped_quantity > 0 AND shipped_quantity < 1000000000000000 AND scale(shipped_quantity) <= 3");
                    table.ForeignKey(
                        name: "fk_delivery_items_deliveries",
                        column: x => x.delivery_id,
                        principalTable: "deliveries",
                        principalColumn: "delivery_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_delivery_items_purchase_order_items",
                        column: x => x.purchase_order_item_id,
                        principalTable: "purchase_order_items",
                        principalColumn: "purchase_order_item_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_delivery_items_received_by",
                        column: x => x.received_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "delivery_discrepancies",
                columns: table => new
                {
                    discrepancy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delivery_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reported_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    discrepancy_type = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: false),
                    affected_quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    attachment_url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    reported_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_delivery_discrepancies", x => x.discrepancy_id);
                    table.CheckConstraint("ck_delivery_discrepancies_id", "uuid_extract_version(discrepancy_id) IS NOT DISTINCT FROM 7");
                    table.CheckConstraint("ck_delivery_discrepancies_quantity", "affected_quantity > 0 AND affected_quantity < 1000000000000000 AND scale(affected_quantity) <= 3");
                    table.CheckConstraint("ck_delivery_discrepancies_type", "discrepancy_type IN ('SHORTAGE', 'EXCESS', 'DAMAGED', 'INCORRECT', 'QUALITY', 'REJECTED')");
                    table.ForeignKey(
                        name: "fk_delivery_discrepancies_delivery_items",
                        column: x => x.delivery_item_id,
                        principalTable: "delivery_items",
                        principalColumn: "delivery_item_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_delivery_discrepancies_users",
                        column: x => x.reported_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_purchase_order",
                table: "deliveries",
                columns: new[] { "purchase_order_id", "delivery_id" });

            migrationBuilder.CreateIndex(
                name: "IX_delivery_discrepancies_reported_by_user_id",
                table: "delivery_discrepancies",
                column: "reported_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ux_delivery_discrepancies_item_type",
                table: "delivery_discrepancies",
                columns: new[] { "delivery_item_id", "discrepancy_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_delivery_items_purchase_order_item_id",
                table: "delivery_items",
                column: "purchase_order_item_id");

            migrationBuilder.CreateIndex(
                name: "IX_delivery_items_received_by_user_id",
                table: "delivery_items",
                column: "received_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ux_delivery_items_delivery_order_item",
                table: "delivery_items",
                columns: new[] { "delivery_id", "purchase_order_item_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE public.deliveries, public.delivery_items, public.delivery_discrepancies IN ACCESS EXCLUSIVE MODE;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM public.deliveries)
                        OR EXISTS (SELECT 1 FROM public.delivery_items)
                        OR EXISTS (SELECT 1 FROM public.delivery_discrepancies) THEN
                        RAISE EXCEPTION 'Cannot remove deliveries with retained shipment or receiving history.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "delivery_discrepancies");

            migrationBuilder.DropTable(
                name: "delivery_items");

            migrationBuilder.DropTable(
                name: "deliveries");
        }
    }
}
