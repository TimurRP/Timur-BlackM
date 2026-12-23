using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    public partial class HairModeration : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "custom_hair_ban_reason",
                table: "preference",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "custom_hair_ban_until_utc",
                table: "preference",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "custom_hair_audit",
                columns: table => new
                {
                    custom_hair_audit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    time_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    actor = table.Column<Guid>(type: "uuid", nullable: true),
                    target = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    operation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    until_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    style_id = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_custom_hair_audit", x => x.custom_hair_audit_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_custom_hair_audit_target_time_utc",
                table: "custom_hair_audit",
                columns: new[] { "target", "time_utc" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "custom_hair_audit");

            migrationBuilder.DropColumn(
                name: "custom_hair_ban_reason",
                table: "preference");

            migrationBuilder.DropColumn(
                name: "custom_hair_ban_until_utc",
                table: "preference");
        }
    }
}
