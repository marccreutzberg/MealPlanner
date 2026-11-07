using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Domain;

namespace MealPlanner.Api.Common.Meals;

/// <summary>
/// What putting dishes in the basket would add, line by line, before anything is added: the same ingredient across
/// dishes and days is one line with the amounts summed (pasta on two days counts twice). Basics ("har vi altid") start
/// unticked; a line already on the shopping list says so, and its amount is added to that item. Pure; no database.
/// </summary>
public static class BasketChecklist
{
    /// <summary>One ingredient line of one dish on one day.</summary>
    public sealed record Source(string Recipe, string Text, string? Quantity, int? IngredientId, string? Ingredient);

    /// <param name="Key">Identifies the line when choosing what to add.</param>
    /// <param name="Uses">How many dish-days need it.</param>
    /// <param name="Basic">The basic it is ("Salt"), or null.</param>
    /// <param name="OnList">Already an open item on the shopping list.</param>
    /// <param name="Checked">Added unless changed: everything but the basics.</param>
    public sealed record Line(string Key, string Name, string? Quantity, List<string> Recipes, int Uses, string? Basic,
        bool OnList, string? OnListQuantity, bool Checked);

    /// <summary>An open shopping list item, to tell which lines are on the list already.</summary>
    public sealed record OpenItem(string Name, string? Quantity);

    /// <summary>A chosen line, optionally with the amount changed.</summary>
    public sealed record Choice(string Key, string? Quantity = null);

    public static List<Line> Build(IEnumerable<Source> sources, Pantry pantry, IEnumerable<OpenItem> openItems)
    {
        var open = openItems.GroupBy(i => IngredientMatcher.Normalize(i.Name)).ToDictionary(g => g.Key, g => g.First());
        return
        [
            .. sources
                .GroupBy(s => s.IngredientId is { } id ? "#" + id : IngredientMatcher.Normalize(s.Text))
                .Select(g =>
                {
                    var first = g.First();
                    // What the recipe says ("lasagneplader") rather than the ingredient it matched ("Pasta"), unless
                    // dishes word it differently; then the ingredient names the line.
                    var sameText = g.Select(s => IngredientMatcher.Normalize(s.Text)).Distinct().Count() == 1;
                    var name = sameText || first.Ingredient is null ? Capitalize(first.Text) : first.Ingredient;
                    var basic = g.Select(s => pantry.Match(s.Text, s.Ingredient)).FirstOrDefault(b => b is not null);
                    // By the line's own name only: that is what the list merges on ("Spaghetti" is not the "Pasta"
                    // already there from the lasagne).
                    var onList = open.GetValueOrDefault(IngredientMatcher.Normalize(name));
                    return new Line(g.Key, name, Quantity.Sum(g.Select(s => s.Quantity)), [.. g.Select(s => s.Recipe).Distinct()],
                        g.Count(), basic, onList is not null, onList?.Quantity, basic is null);
                }),
        ];
    }

    /// <summary>
    /// The lines to add: the given choices (with their amounts when changed), or when none are given every ticked line.
    /// Unknown keys are ignored.
    /// </summary>
    public static List<Line> Choose(List<Line> lines, List<Choice>? choices)
    {
        if (choices is null) return [.. lines.Where(l => l.Checked)];
        var byKey = lines.ToDictionary(l => l.Key);
        return
        [
            .. choices.Where(c => byKey.ContainsKey(c.Key)).DistinctBy(c => c.Key)
                .Select(c => string.IsNullOrWhiteSpace(c.Quantity) ? byKey[c.Key] : byKey[c.Key] with { Quantity = c.Quantity.Trim() }),
        ];
    }

    private static string Capitalize(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length == 0 ? trimmed : char.ToUpperInvariant(trimmed[0]) + trimmed[1..];
    }
}
