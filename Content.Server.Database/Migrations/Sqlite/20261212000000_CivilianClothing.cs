// BlackM
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Sqlite;

[DbContext(typeof(SqliteServerDbContext))]
[Migration("20261212000000_CivilianClothing")]
public sealed class CivilianClothing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "civilian_clothing", table: "profile", type: "TEXT", nullable: true, defaultValue: "CivilianClothingCasual");
        migrationBuilder.AddColumn<int>(
            name: "civilian_clothing_seed", table: "profile", type: "INTEGER", nullable: false, defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE \"profile\" DROP COLUMN \"civilian_clothing_seed\";");
        migrationBuilder.Sql("ALTER TABLE \"profile\" DROP COLUMN \"civilian_clothing\";");
    }
}
