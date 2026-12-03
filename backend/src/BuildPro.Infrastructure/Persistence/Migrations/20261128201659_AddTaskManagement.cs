using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "task_id",
                table: "material_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "tasks",
                columns: table => new
                {
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assigned_to_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tasks", x => x.task_id);
                    table.UniqueConstraint("ak_tasks_id_project", x => new { x.task_id, x.project_id });
                    table.CheckConstraint("ck_tasks_assignee", "status = 'NOT_STARTED' OR assigned_to_user_id IS NOT NULL");
                    table.CheckConstraint("ck_tasks_id", "task_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_tasks_status", "status IN ('NOT_STARTED', 'IN_PROGRESS', 'COMPLETED')");
                    table.CheckConstraint("ck_tasks_title", "title = btrim(title, U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000') AND title <> '' AND char_length(title) <= 200 AND title !~ U&'[\\0001-\\001F\\007F-\\009F]'");
                    table.ForeignKey(
                        name: "fk_tasks_projects",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tasks_users",
                        column: x => x.assigned_to_user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "task_material_requirements",
                columns: table => new
                {
                    task_material_requirement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    task_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: false),
                    required_quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_task_material_requirements", x => x.task_material_requirement_id);
                    table.CheckConstraint("ck_task_material_requirements_id", "task_material_requirement_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_task_material_requirements_quantity", "required_quantity > 0 AND required_quantity < 1000000000000000 AND scale(required_quantity) <= 3");
                    table.CheckConstraint("ck_task_material_requirements_unit", "unit = btrim(unit, U&'\\0009\\000A\\000B\\000C\\000D\\0020\\0085\\00A0\\1680\\2000\\2001\\2002\\2003\\2004\\2005\\2006\\2007\\2008\\2009\\200A\\2028\\2029\\202F\\205F\\3000') AND unit <> '' AND char_length(unit) <= 32 AND unit !~ U&'[\\0001-\\001F\\007F-\\009F]'");
                    table.ForeignKey(
                        name: "fk_task_material_requirements_materials",
                        column: x => x.material_id,
                        principalTable: "materials",
                        principalColumn: "material_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_task_material_requirements_tasks",
                        column: x => x.task_id,
                        principalTable: "tasks",
                        principalColumn: "task_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_material_requests_task_project",
                table: "material_requests",
                columns: new[] { "task_id", "project_id" });

            migrationBuilder.CreateIndex(
                name: "ix_task_material_requirements_material",
                table: "task_material_requirements",
                column: "material_id");

            migrationBuilder.CreateIndex(
                name: "ux_task_material_requirements_task_material",
                table: "task_material_requirements",
                columns: new[] { "task_id", "material_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tasks_assignee_project",
                table: "tasks",
                columns: new[] { "assigned_to_user_id", "project_id" });

            migrationBuilder.CreateIndex(
                name: "ix_tasks_project_status_id",
                table: "tasks",
                columns: new[] { "project_id", "status", "task_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_material_requests_tasks_same_project",
                table: "material_requests",
                columns: new[] { "task_id", "project_id" },
                principalTable: "tasks",
                principalColumns: new[] { "task_id", "project_id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM public.tasks) THEN
                        RAISE EXCEPTION 'Task Management rollback would discard retained tasks, requirements or request links'
                            USING ERRCODE = 'check_violation';
                    END IF;
                END
                $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_material_requests_tasks_same_project",
                table: "material_requests");

            migrationBuilder.DropTable(
                name: "task_material_requirements");

            migrationBuilder.DropTable(
                name: "tasks");

            migrationBuilder.DropIndex(
                name: "ix_material_requests_task_project",
                table: "material_requests");

            migrationBuilder.DropColumn(
                name: "task_id",
                table: "material_requests");
        }
    }
}
