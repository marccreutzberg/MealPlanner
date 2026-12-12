using MealPlanner.Api.Domain;

namespace MealPlanner.Api.Common.Matching;

/// <summary>An ingredient's keywords and exclusions as Claude sees them.</summary>
public static class IngredientWords
{
    public static List<string> Keywords(IEnumerable<IngredientAlias> aliases) =>
        [.. aliases.Where(a => !a.IsExclusion).Select(a => a.Text)];

    /// <summary>Exclusions checked in the part of the heading that names the product.</summary>
    public static List<string> Exclusions(IEnumerable<IngredientAlias> aliases) =>
        [.. aliases.Where(a => a.IsExclusion && !a.AppliesToWholeOffer).Select(a => a.Text)];

    /// <summary>Exclusions checked as whole words in the whole offer.</summary>
    public static List<string> OfferExclusions(IEnumerable<IngredientAlias> aliases) =>
        [.. aliases.Where(a => a.IsExclusion && a.AppliesToWholeOffer).Select(a => a.Text)];

    /// <summary>Words that are both a keyword and an exclusion of either kind: the ingredient contradicts itself.</summary>
    public static List<string> Conflicts(IEnumerable<IngredientAlias> aliases)
    {
        var list = aliases.ToList();
        var keywords = Keywords(list).ToHashSet();
        return [.. list.Where(a => a.IsExclusion && keywords.Contains(a.Text)).Select(a => a.Text).Distinct()];
    }

    public static string ConflictWarning(string word) => $"'{word}' is both a keyword and an exclusion";
}
