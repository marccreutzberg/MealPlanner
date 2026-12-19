using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Common.Lists;

/// <summary>
/// "Rugbrød køber vi som Schulstad": the household's standing variant per item name. Set when an offer is chosen on the
/// list or the variant is corrected by hand; given to the item whenever it is added without a variant.
/// </summary>
public static class VariantMemory
{
    // Words that open a heading without naming a brand ("Det Gode rugbrød", "Økologisk letmælk").
    private static readonly HashSet<string> NotBrands = new(StringComparer.OrdinalIgnoreCase)
    {
        "det", "den", "dansk", "danske", "økologisk", "økologiske", "øko", "frisk", "friske", "hel", "hele", "stor",
        "store", "alle", "ny", "nye", "ekstra", "ægte", "fersk", "ferske", "frosne", "udvalgte",
    };

    /// <summary>
    /// The brand in an offer heading: its first word ("SCHULSTAD Rugbrød, boller…" → "Schulstad"). Null when the first
    /// word is not a brand: a half word ("Softkerne-"), an abbreviation ("Dr."), or the product itself ("Rugbrød fra
    /// bageren", "Solsikkerugbrød").
    /// </summary>
    public static string? BrandOf(string heading, string itemName)
    {
        var first = heading.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (first is null || first.EndsWith('-')) return null;
        var word = first.TrimEnd(',', '.', ':', ';', '!');
        if (word.Length < 3 || first.EndsWith('.') || char.IsDigit(word[0])) return null;
        if (NotBrands.Contains(word)) return null;

        var normalizedWord = IngredientMatcher.Normalize(word);
        var normalizedItem = IngredientMatcher.Normalize(itemName);
        if (normalizedItem.Length == 0 || normalizedItem.Contains(normalizedWord, StringComparison.Ordinal)
            || normalizedWord.Contains(normalizedItem, StringComparison.Ordinal))
            return null;

        // Lidl writes brands in capitals: "MADVÆRKET" → "Madværket".
        return word.Any(char.IsLower) ? word : char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant();
    }

    /// <summary>Remembers <paramref name="variant"/> for the item name; null or blank forgets it. Does not save.</summary>
    public static async Task RememberAsync(AppDbContext db, int householdId, string itemName, string? variant,
        CancellationToken ct)
    {
        var name = IngredientMatcher.Normalize(itemName);
        var preference = await db.ItemVariantPreferences
            .FirstOrDefaultAsync(p => p.HouseholdId == householdId && p.ItemName == name, ct);
        if (string.IsNullOrWhiteSpace(variant))
        {
            if (preference is not null) db.ItemVariantPreferences.Remove(preference);
        }
        else if (preference is null)
        {
            db.ItemVariantPreferences.Add(new ItemVariantPreference
            {
                HouseholdId = householdId, ItemName = name, Variant = variant.Trim(),
            });
        }
        else
        {
            preference.Variant = variant.Trim();
        }
    }

    /// <summary>The household's remembered variants by normalized item name.</summary>
    public static async Task<Dictionary<string, string>> LoadAsync(AppDbContext db, int householdId, CancellationToken ct) =>
        await db.ItemVariantPreferences.Where(p => p.HouseholdId == householdId)
            .ToDictionaryAsync(p => p.ItemName, p => p.Variant, ct);
}
