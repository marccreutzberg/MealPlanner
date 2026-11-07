using MealPlanner.Api.Common.Matching;

namespace MealPlanner.Api.Common.Meals;

/// <summary>
/// The household's basics ("har vi altid") and whether a recipe line is one of them. A basic matches a line when it is
/// a whole word in the line ("salt og peber", "1 dl mel") or the line's matched ingredient. Not as part of a word:
/// "mel" must not catch "karamel", "peber" not "peberfrugt". Pure; no database.
/// </summary>
public sealed class Pantry
{
    /// <summary>What a new household starts with; the family changes it in the app.</summary>
    public static readonly string[] Defaults =
        ["Salt", "Peber", "Olie", "Olivenolie", "Rapsolie", "Mel", "Hvedemel", "Sukker", "Bouillon", "Eddike"];

    private readonly List<(string Name, string Key)> items;

    public Pantry(IEnumerable<string> names) =>
        items = [.. names.Select(n => (n, Key(n))).Where(x => x.Item2.Length > 0).DistinctBy(x => x.Item2)];

    public static Pantry Empty { get; } = new([]);

    /// <summary>The basic a line is, or null. <paramref name="ingredient"/> is the matched ingredient's name, if any.</summary>
    public string? Match(string lineText, string? ingredient = null)
    {
        var text = " " + Key(lineText) + " ";
        var matched = ingredient is null ? null : Key(ingredient);
        foreach (var (name, key) in items)
            if (key == matched || text.Contains(" " + key + " ", StringComparison.Ordinal)) return name;
        return null;
    }

    /// <summary>Lower case, punctuation as spaces: "Salt & peber," -> "salt peber".</summary>
    public static string Key(string text) =>
        string.Join(' ', IngredientMatcher.Normalize(text)
            .Split([' ', ',', '.', '/', '-', '&'], StringSplitOptions.RemoveEmptyEntries));
}
