using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    public partial class CustomHairLibrary : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "custom_hair_style_id",
                table: "profile",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "custom_hair_banned",
                table: "preference",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "custom_hair_granted",
                table: "preference",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "custom_hair_asset",
                columns: table => new
                {
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    payload = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_custom_hair_asset", x => x.hash);
                });

            migrationBuilder.CreateTable(
                name: "custom_hair_style",
                columns: table => new
                {
                    custom_hair_style_id = table.Column<Guid>(type: "uuid", nullable: false),
                    preference_id = table.Column<int>(type: "integer", nullable: false),
                    library_slot = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    base_marking = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    asset_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false)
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

            migrationBuilder.AddForeignKey(
                name: "FK_profile_custom_hair_style_custom_hair_style_id",
                table: "profile",
                column: "custom_hair_style_id",
                principalTable: "custom_hair_style",
                principalColumn: "custom_hair_style_id",
                onDelete: ReferentialAction.SetNull);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_profile_custom_hair_style_custom_hair_style_id",
                table: "profile");

            migrationBuilder.DropTable(
                name: "custom_hair_style");

            migrationBuilder.DropTable(
                name: "custom_hair_asset");

            migrationBuilder.DropIndex(
                name: "IX_profile_custom_hair_style_id",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "custom_hair_style_id",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "custom_hair_banned",
                table: "preference");
            migrationBuilder.DropColumn(
                name: "custom_hair_granted",
                table: "preference");
        }
    }
}
