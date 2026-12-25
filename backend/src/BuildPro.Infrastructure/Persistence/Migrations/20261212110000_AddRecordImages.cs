using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildPro.Infrastructure.Persistence.Migrations;

public partial class AddRecordImages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "image_key", table: "projects",
            type: "character varying(36)", maxLength: 36, nullable: true);
        migrationBuilder.AddColumn<string>(name: "image_key", table: "materials",
            type: "character varying(36)", maxLength: 36, nullable: true);
        migrationBuilder.AddColumn<string>(name: "image_key", table: "supplier_materials",
            type: "character varying(36)", maxLength: 36, nullable: true);
        migrationBuilder.AddColumn<string>(name: "image_key", table: "organizations",
            type: "character varying(36)", maxLength: 36, nullable: true);
        migrationBuilder.AddColumn<string>(name: "image_key", table: "users",
            type: "character varying(36)", maxLength: 36, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "image_key", table: "projects");
        migrationBuilder.DropColumn(name: "image_key", table: "materials");
        migrationBuilder.DropColumn(name: "image_key", table: "supplier_materials");
        migrationBuilder.DropColumn(name: "image_key", table: "organizations");
        migrationBuilder.DropColumn(name: "image_key", table: "users");
    }
}
