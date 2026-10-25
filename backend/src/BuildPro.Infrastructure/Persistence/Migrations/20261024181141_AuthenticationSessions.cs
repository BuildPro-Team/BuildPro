using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuthenticationSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "authentication_sessions",
                columns: table => new
                {
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    transport = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_activity_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    idle_timeout_seconds = table.Column<int>(type: "integer", nullable: false),
                    absolute_expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_authentication_sessions", x => x.session_id);
                    table.CheckConstraint("ck_authentication_sessions_digest", "octet_length(token_hash) = 32");
                    table.CheckConstraint("ck_authentication_sessions_id", "session_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_authentication_sessions_lifetime", "idle_timeout_seconds > 0 AND idle_timeout_seconds <= EXTRACT(EPOCH FROM (absolute_expires_at - created_at)) AND absolute_expires_at > created_at AND last_activity_at >= created_at AND last_activity_at < absolute_expires_at AND (revoked_at IS NULL OR revoked_at >= created_at)");
                    table.CheckConstraint("ck_authentication_sessions_transport", "transport IN ('WEB_COOKIE', 'MOBILE_BEARER')");
                    table.ForeignKey(
                        name: "fk_authentication_sessions_users",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_authentication_sessions_absolute_expires_at",
                table: "authentication_sessions",
                column: "absolute_expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_authentication_sessions_user_id",
                table: "authentication_sessions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_authentication_sessions_token_hash",
                table: "authentication_sessions",
                column: "token_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "authentication_sessions");
        }
    }
}
