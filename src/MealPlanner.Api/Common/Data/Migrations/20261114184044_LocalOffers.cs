using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealPlanner.Api.Common.Data.Migrations
{
    /// <inheritdoc />
    public partial class LocalOffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Offers_TjekId",
                table: "Offers");

            migrationBuilder.AlterColumn<string>(
                name: "TjekId",
                table: "Offers",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50);

            migrationBuilder.AddColumn<int>(
                name: "LocalOfferId",
                table: "Offers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "Offers",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                // Every offer so far came from Tjek.
                defaultValue: "Tjek");

            migrationBuilder.CreateTable(
                name: "LocalOffers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StoreId = table.Column<int>(type: "int", nullable: false),
                    Heading = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    IngredientId = table.Column<int>(type: "int", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    BuyCount = table.Column<int>(type: "int", nullable: false),
                    PrePrice = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: true),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastConfirmedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndedUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocalOffers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LocalOffers_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LocalOffers_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Offers_LocalOfferId",
                table: "Offers",
                column: "LocalOfferId",
                unique: true,
                filter: "[LocalOfferId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Offers_TjekId",
                table: "Offers",
                column: "TjekId",
                unique: true,
                filter: "[TjekId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LocalOffers_IngredientId",
                table: "LocalOffers",
                column: "IngredientId");

            migrationBuilder.CreateIndex(
                name: "IX_LocalOffers_StoreId_IngredientId",
                table: "LocalOffers",
                columns: new[] { "StoreId", "IngredientId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Offers_LocalOffers_LocalOfferId",
                table: "Offers",
                column: "LocalOfferId",
                principalTable: "LocalOffers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Local offer rows have no Tjek id and cannot stay once TjekId is required again.
            migrationBuilder.Sql("DELETE FROM [Offers] WHERE [Source] = 'Local'");

            migrationBuilder.DropForeignKey(
                name: "FK_Offers_LocalOffers_LocalOfferId",
                table: "Offers");

            migrationBuilder.DropTable(
                name: "LocalOffers");

            migrationBuilder.DropIndex(
                name: "IX_Offers_LocalOfferId",
                table: "Offers");

            migrationBuilder.DropIndex(
                name: "IX_Offers_TjekId",
                table: "Offers");

            migrationBuilder.DropColumn(
                name: "LocalOfferId",
                table: "Offers");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "Offers");

            migrationBuilder.AlterColumn<string>(
                name: "TjekId",
                table: "Offers",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Offers_TjekId",
                table: "Offers",
                column: "TjekId",
                unique: true);
        }
    }
}
