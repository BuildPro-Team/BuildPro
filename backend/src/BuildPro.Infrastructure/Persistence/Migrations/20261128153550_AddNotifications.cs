using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "client_message_id",
                table: "messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "notifications",
                columns: table => new
                {
                    notification_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    notification_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    is_read = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notifications", x => x.notification_id);
                    table.UniqueConstraint("ak_notifications_id_recipient", x => new { x.notification_id, x.recipient_user_id });
                    table.CheckConstraint("ck_notifications_type", "notification_type IN ('MaterialRequestSubmitted', 'MaterialRequestApproved', 'MaterialRequestRejected', 'MaterialRequestModificationRequested', 'RfqInvitation', 'QuotationSubmitted', 'PurchaseOrderIssued', 'DeliveryDispatched', 'DeliveryArrived', 'DeliveryReceiptConfirmed', 'NewMessage')");
                    table.ForeignKey(
                        name: "FK_notifications_users_recipient_user_id",
                        column: x => x.recipient_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notification_links",
                columns: table => new
                {
                    notification_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipient_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_key = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    resource_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification_links", x => x.notification_id);
                    table.CheckConstraint("ck_notification_links_resource", "(resource_type = 'RFQ' AND supplier) OR (resource_type IN ('MATERIAL_REQUEST', 'QUOTATION', 'CONVERSATION') AND NOT supplier) OR resource_type IN ('PURCHASE_ORDER', 'DELIVERY')");
                    table.ForeignKey(
                        name: "FK_notification_links_notifications_notification_id_recipient_~",
                        columns: x => new { x.notification_id, x.recipient_user_id },
                        principalTable: "notifications",
                        principalColumns: new[] { "notification_id", "recipient_user_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_messages_sender_retry",
                table: "messages",
                columns: new[] { "client_message_id", "conversation_id", "sender_user_id" },
                unique: true,
                filter: "client_message_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_notification_links_notification_id_recipient_user_id",
                table: "notification_links",
                columns: new[] { "notification_id", "recipient_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_links_recipient_user_id_event_key",
                table: "notification_links",
                columns: new[] { "recipient_user_id", "event_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notifications_recipient_user_id_created_at_notification_id",
                table: "notifications",
                columns: new[] { "recipient_user_id", "created_at", "notification_id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "IX_notifications_recipient_user_id_is_read_created_at_notifica~",
                table: "notifications",
                columns: new[] { "recipient_user_id", "is_read", "created_at", "notification_id" },
                descending: new[] { false, false, true, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM public.notifications)
                        OR EXISTS (SELECT 1 FROM public.messages WHERE client_message_id IS NOT NULL) THEN
                        RAISE EXCEPTION 'Cannot remove retained notification history or message retry keys.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "notification_links");

            migrationBuilder.DropTable(
                name: "notifications");

            migrationBuilder.DropIndex(
                name: "ux_messages_sender_retry",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "client_message_id",
                table: "messages");
        }
    }
}
