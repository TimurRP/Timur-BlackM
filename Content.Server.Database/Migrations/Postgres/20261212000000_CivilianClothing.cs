// BlackM
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Postgres;

[DbContext(typeof(PostgresServerDbContext))]
[Migration("20261212000000_CivilianClothing")]
public sealed class CivilianClothing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "civilian_clothing", table: "profile", type: "text", nullable: true, defaultValue: "CivilianClothingCasual");
        migrationBuilder.AddColumn<int>(
            name: "civilian_clothing_seed", table: "profile", type: "integer", nullable: false, defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "civilian_clothing_seed", table: "profile");
        migrationBuilder.DropColumn(name: "civilian_clothing", table: "profile");
    }
}
