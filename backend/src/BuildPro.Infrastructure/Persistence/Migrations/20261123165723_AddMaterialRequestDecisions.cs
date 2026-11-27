using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialRequestDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "material_request_decisions",
                columns: table => new
                {
                    material_request_decision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    comments = table.Column<string>(type: "text", nullable: true),
                    decided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_material_request_decisions", x => x.material_request_decision_id);
                    table.CheckConstraint("ck_material_request_decisions_decision", "decision IN ('APPROVED', 'REJECTED', 'MODIFICATION_REQUESTED')");
                    table.CheckConstraint("ck_material_request_decisions_id", "uuid_extract_version(material_request_decision_id) IS NOT DISTINCT FROM 7");
                    table.ForeignKey(
                        name: "fk_material_request_decisions_requests",
                        column: x => x.material_request_id,
                        principalTable: "material_requests",
                        principalColumn: "material_request_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_material_request_decisions_users",
                        column: x => x.decided_by_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_material_request_decisions_history",
                table: "material_request_decisions",
                columns: new[] { "material_request_id", "decided_at", "material_request_decision_id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_material_request_decisions_user_id",
                table: "material_request_decisions",
                column: "decided_by_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE public.material_request_decisions IN ACCESS EXCLUSIVE MODE;
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM public.material_request_decisions) THEN
                        RAISE EXCEPTION 'Material Request decision history must be retained';
                    END IF;
                END
                $$;
                """);
            migrationBuilder.DropTable(
                name: "material_request_decisions");
        }
    }
}
