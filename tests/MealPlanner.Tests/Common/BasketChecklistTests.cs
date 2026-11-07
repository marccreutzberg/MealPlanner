using MealPlanner.Api.Common.Meals;

namespace MealPlanner.Tests.Common;

public class BasketChecklistTests
{
    private static BasketChecklist.Source Pasta(string text, string? quantity, int? ingredientId = null, string? ingredient = null) =>
        new("Pasta med kødsauce", text, quantity, ingredientId, ingredient);

    private static readonly Pantry Basics = new(["Salt", "Olie"]);

    // Pasta on Tuesday and Thursday: every line twice.
    private static readonly BasketChecklist.Source[] TwoDays =
    [
        Pasta("hakket oksekød", "500 g", 7, "Hakket oksekød"), Pasta("spaghetti", "500 g"), Pasta("salt", null),
        Pasta("olie til stegning", "1 spsk"),
        Pasta("hakket oksekød", "500 g", 7, "Hakket oksekød"), Pasta("spaghetti", "500 g"), Pasta("salt", null),
        Pasta("olie til stegning", "1 spsk"),
    ];

    [Fact]
    public void A_dish_on_two_days_counts_twice()
    {
        var lines = BasketChecklist.Build(TwoDays, Basics, []);

        var meat = lines.Single(l => l.Name == "Hakket oksekød");
        Assert.Equal(2, meat.Uses);
        Assert.Equal("1 kg", meat.Quantity);
        Assert.Equal(["Pasta med kødsauce"], meat.Recipes);
    }

    [Fact]
    public void Basics_start_unticked_and_the_rest_ticked()
    {
        var lines = BasketChecklist.Build(TwoDays, Basics, []);

        Assert.Equal(["Olie til stegning", "Salt"], lines.Where(l => !l.Checked).Select(l => l.Name).Order());
        Assert.Equal("Olie", lines.Single(l => l.Name == "Olie til stegning").Basic);
        Assert.All(lines.Where(l => l.Basic is null), l => Assert.True(l.Checked));
    }

    [Fact]
    public void A_line_already_on_the_list_is_marked()
    {
        var lines = BasketChecklist.Build(TwoDays, Basics, [new("spaghetti", "1 pakke")]);

        var spaghetti = lines.Single(l => l.Name == "Spaghetti");
        Assert.True(spaghetti.OnList);
        Assert.Equal("1 pakke", spaghetti.OnListQuantity);
        Assert.False(lines.Single(l => l.Name == "Hakket oksekød").OnList);
    }

    [Fact]
    public void The_line_keeps_the_recipe_wording_unless_dishes_word_it_differently()
    {
        BasketChecklist.Source Line(string recipe, string text) => new(recipe, text, "1 pakke", 37, "Pasta");

        Assert.Equal("Lasagneplader", BasketChecklist.Build([Line("Lasagne", "lasagneplader")], Basics, []).Single().Name);
        Assert.Equal("Pasta", BasketChecklist.Build([Line("Lasagne", "lasagneplader"), Line("Pasta", "spaghetti")], Basics, [])
            .Single().Name);
    }

    [Fact]
    public void Only_a_list_item_with_the_line_name_counts_as_on_the_list() =>
        Assert.False(BasketChecklist.Build([new("Pasta", "spaghetti", null, 37, "Pasta")], Basics, [new("Pasta", "1 pakke")])
            .Single().OnList);

    [Fact]
    public void Without_choices_the_ticked_lines_are_added()
    {
        var lines = BasketChecklist.Build(TwoDays, Basics, []);

        Assert.Equal(["Hakket oksekød", "Spaghetti"], BasketChecklist.Choose(lines, null).Select(l => l.Name).Order());
    }

    [Fact]
    public void Choices_pick_lines_and_may_change_the_amount()
    {
        var lines = BasketChecklist.Build(TwoDays, Basics, []);
        var meatKey = lines.Single(l => l.Name == "Hakket oksekød").Key;
        var saltKey = lines.Single(l => l.Name == "Salt").Key;

        var chosen = BasketChecklist.Choose(lines, [new(meatKey, "500 g"), new(saltKey), new("unknown")]);

        Assert.Equal([("Hakket oksekød", "500 g"), ("Salt", (string?)null)], chosen.Select(l => (l.Name, l.Quantity)));
    }
}
