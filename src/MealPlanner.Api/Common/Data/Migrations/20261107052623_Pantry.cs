using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealPlanner.Api.Common.Data.Migrations
{
    /// <inheritdoc />
    public partial class Pantry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PantryItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HouseholdId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PantryItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PantryItems_Households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalTable: "Households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PantryItems_HouseholdId_Name",
                table: "PantryItems",
                columns: new[] { "HouseholdId", "Name" },
                unique: true);

            // Existing households start with the default basics, like a new one does in SeedData.
            migrationBuilder.Sql("""
                INSERT INTO PantryItems (HouseholdId, Name)
                SELECT h.Id, d.Name FROM Households h
                CROSS JOIN (VALUES (N'Salt'), (N'Peber'), (N'Olie'), (N'Olivenolie'), (N'Rapsolie'), (N'Mel'),
                                   (N'Hvedemel'), (N'Sukker'), (N'Bouillon'), (N'Eddike')) AS d(Name);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PantryItems");
        }
    }
}
