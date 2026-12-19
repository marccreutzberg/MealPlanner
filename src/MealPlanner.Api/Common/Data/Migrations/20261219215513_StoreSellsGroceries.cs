using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealPlanner.Api.Common.Data.Migrations
{
    /// <inheritdoc />
    public partial class StoreSellsGroceries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "SellsGroceries",
                table: "Stores",
                type: "bit",
                nullable: false,
                defaultValue: true);

            // Thansen and Jem & Fix sell toilet paper and batteries, not food.
            migrationBuilder.Sql("UPDATE Stores SET SellsGroceries = 0 WHERE TjekDealerId IN ('bf85Cg', '6c6bf')");

            // Their food matches go now rather than at the next fetch; mappings made by hand stay.
            migrationBuilder.Sql("""
                DELETE oi FROM OfferIngredients oi
                JOIN Offers o ON o.Id = oi.OfferId
                JOIN Stores s ON s.Id = o.StoreId
                JOIN Ingredients i ON i.Id = oi.IngredientId
                JOIN Categories c ON c.Id = i.CategoryId
                WHERE s.SellsGroceries = 0 AND o.IsManuallyMapped = 0
                  AND c.Name NOT IN (N'Husholdning', N'Personlig pleje', N'Andet')
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SellsGroceries",
                table: "Stores");
        }
    }
}
