using MealPlanner.Api.Common.Meals;

namespace MealPlanner.Tests.Common;

public class PantryTests
{
    private static readonly Pantry Basics = new(Pantry.Defaults);

    [Theory]
    [InlineData("salt", "Salt")]
    [InlineData("Salt og peber", "Salt")]
    [InlineData("friskkværnet peber", "Peber")]
    [InlineData("1 dl mel", "Mel")]
    [InlineData("olie til stegning", "Olie")]
    [InlineData("olivenolie", "Olivenolie")]
    public void Basic_as_a_whole_word_matches(string line, string basic) => Assert.Equal(basic, Basics.Match(line));

    [Theory]
    [InlineData("karamel")]
    [InlineData("rød peberfrugt")]
    [InlineData("hakket oksekød 8-12%")]
    [InlineData("sukkerærter")]
    public void Basic_inside_another_word_does_not_match(string line) => Assert.Null(Basics.Match(line));

    [Fact]
    public void The_matched_ingredient_counts_too() => Assert.Equal("Bouillon", Basics.Match("1 terning hønse", "Bouillon"));

    [Fact]
    public void Names_are_compared_without_case_or_punctuation() =>
        Assert.Equal("Salt & peber", new Pantry(["Salt & peber"]).Match("SALT, PEBER"));
}
