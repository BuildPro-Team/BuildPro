using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMessaging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "conversations",
                columns: table => new
                {
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    context_type = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    context_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversations", x => x.conversation_id);
                    table.CheckConstraint("ck_conversations_context", "(context_type = 'PROJECT' AND context_id IS NULL) OR (context_type IN ('RFQ', 'PO', 'DELIVERY') AND context_id IS NOT NULL)");
                    table.CheckConstraint("ck_conversations_id", "uuid_extract_version(conversation_id) IS NOT DISTINCT FROM 7");
                    table.ForeignKey(
                        name: "fk_conversations_creators",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conversations_projects",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "conversation_participants",
                columns: table => new
                {
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    joined_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversation_participants", x => new { x.conversation_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_conversation_participants_conversations",
                        column: x => x.conversation_id,
                        principalTable: "conversations",
                        principalColumn: "conversation_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conversation_participants_users",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "messages",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sender_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_messages", x => x.message_id);
                    table.CheckConstraint("ck_messages_content", "char_length(content) BETWEEN 1 AND 2000 AND content ~ '[^[:space:]]'");
                    table.CheckConstraint("ck_messages_id", "uuid_extract_version(message_id) IS NOT DISTINCT FROM 7");
                    table.ForeignKey(
                        name: "fk_messages_conversation_participants",
                        columns: x => new { x.conversation_id, x.sender_user_id },
                        principalTable: "conversation_participants",
                        principalColumns: new[] { "conversation_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_conversation_participants_user_conversation",
                table: "conversation_participants",
                columns: new[] { "user_id", "conversation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_conversations_created_by_user_id",
                table: "conversations",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_conversations_project_id",
                table: "conversations",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_messages_conversation_history",
                table: "messages",
                columns: new[] { "conversation_id", "sent_at", "message_id" });

            migrationBuilder.CreateIndex(
                name: "IX_messages_conversation_id_sender_user_id",
                table: "messages",
                columns: new[] { "conversation_id", "sender_user_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE public.conversations, public.conversation_participants, public.messages IN ACCESS EXCLUSIVE MODE;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM public.conversations)
                        OR EXISTS (SELECT 1 FROM public.conversation_participants)
                        OR EXISTS (SELECT 1 FROM public.messages) THEN
                        RAISE EXCEPTION 'Cannot remove messaging with retained conversation history.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "messages");

            migrationBuilder.DropTable(
                name: "conversation_participants");

            migrationBuilder.DropTable(
                name: "conversations");
        }
    }
}
