using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Domain;

namespace MealPlanner.Tests.Common;

public class RecipeRelinkerTests
{
    // "Pita med tun og skinke" was saved before "Tun" and "Kogt skinke" existed (7/11 2026).
    private static readonly IngredientMatcher Matcher = new(
    [
        new(48, "Tun", ["tun"], []),
        new(60, "Kogt skinke", ["kogt skinke", "hamburgerryg"], []),
        new(17, "Oksebøffer", ["culotte"], ["skinke"]),
    ]);

    [Fact]
    public void Lines_without_an_ingredient_find_one_added_later()
    {
        List<RecipeIngredient> lines =
        [
            new() { Text = "tun i vand" },
            new() { Text = "kogt skinke" },
            new() { Text = "pitabrød" },
        ];

        Assert.Equal(2, RecipeRelinker.Relink(lines, Matcher));
        Assert.Equal([48, 60, null], lines.Select(l => l.IngredientId));
    }

    [Fact]
    public void A_line_that_has_an_ingredient_keeps_it()
    {
        var line = new RecipeIngredient { Text = "tun", IngredientId = 99 };

        Assert.Equal(0, RecipeRelinker.Relink([line], Matcher));
        Assert.Equal(99, line.IngredientId);
    }
}
