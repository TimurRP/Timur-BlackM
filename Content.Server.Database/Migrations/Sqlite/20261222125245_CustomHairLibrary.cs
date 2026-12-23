using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    public partial class CustomHairLibrary : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "custom_hair_banned",
                table: "preference",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "custom_hair_granted",
                table: "preference",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "custom_hair_asset",
                columns: table => new
                {
                    hash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    payload = table.Column<byte[]>(type: "BLOB", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_custom_hair_asset", x => x.hash);
                });

            migrationBuilder.CreateTable(
                name: "custom_hair_style",
                columns: table => new
                {
                    custom_hair_style_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    preference_id = table.Column<int>(type: "INTEGER", nullable: false),
                    library_slot = table.Column<int>(type: "INTEGER", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    base_marking = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    asset_hash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    revision = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_custom_hair_style", x => x.custom_hair_style_id);
                    table.CheckConstraint("ck_custom_hair_library_slot", "library_slot >= 0 AND library_slot < 8");
                    table.ForeignKey(
                        name: "FK_custom_hair_style_custom_hair_asset_custom_hair_asset_hash",
                        column: x => x.asset_hash,
                        principalTable: "custom_hair_asset",
                        principalColumn: "hash",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_custom_hair_style_preference_preference_id",
                        column: x => x.preference_id,
                        principalTable: "preference",
                        principalColumn: "preference_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("ALTER TABLE profile ADD COLUMN custom_hair_style_id TEXT NULL REFERENCES custom_hair_style(custom_hair_style_id) ON DELETE SET NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_profile_custom_hair_style_id",
                table: "profile",
                column: "custom_hair_style_id");

            migrationBuilder.CreateIndex(
                name: "IX_custom_hair_style_asset_hash",
                table: "custom_hair_style",
                column: "asset_hash");

            migrationBuilder.CreateIndex(
                name: "IX_custom_hair_style_preference_id_library_slot",
                table: "custom_hair_style",
                columns: new[] { "preference_id", "library_slot" },
                unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IX_profile_custom_hair_style_id;");
            migrationBuilder.Sql("ALTER TABLE profile DROP COLUMN custom_hair_style_id;");
            migrationBuilder.Sql("ALTER TABLE preference DROP COLUMN custom_hair_banned;");
            migrationBuilder.Sql("ALTER TABLE preference DROP COLUMN custom_hair_granted;");
            migrationBuilder.DropTable(name: "custom_hair_style");
            migrationBuilder.DropTable(name: "custom_hair_asset");
        }
    }
}
