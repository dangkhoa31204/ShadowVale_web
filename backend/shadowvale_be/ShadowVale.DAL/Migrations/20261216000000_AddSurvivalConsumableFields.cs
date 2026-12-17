using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShadowVale.DAL.Migrations;

// Hunger and thirst points a consumable restores; negative values take points away
public partial class AddSurvivalConsumableFields : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "restore_hunger", schema: "shadowvale", table: "consumables",
            type: "integer", nullable: false, defaultValue: 0);
        migrationBuilder.AddColumn<int>(
            name: "restore_thirst", schema: "shadowvale", table: "consumables",
            type: "integer", nullable: false, defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "restore_hunger", schema: "shadowvale", table: "consumables");
        migrationBuilder.DropColumn(name: "restore_thirst", schema: "shadowvale", table: "consumables");
    }
}
