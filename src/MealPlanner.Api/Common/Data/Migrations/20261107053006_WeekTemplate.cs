using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MealPlanner.Api.Common.Data.Migrations
{
    /// <inheritdoc />
    public partial class WeekTemplate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsBreadDay",
                table: "Recipes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "MealWeekTemplate",
                table: "Households",
                type: "nchar(7)",
                fixedLength: true,
                maxLength: 7,
                nullable: false,
                defaultValue: "B121--2");

            migrationBuilder.AddColumn<int>(
                name: "RepeatAfterDays",
                table: "Households",
                type: "int",
                nullable: false,
                defaultValue: 21);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsBreadDay",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "MealWeekTemplate",
                table: "Households");

            migrationBuilder.DropColumn(
                name: "RepeatAfterDays",
                table: "Households");
        }
    }
}
