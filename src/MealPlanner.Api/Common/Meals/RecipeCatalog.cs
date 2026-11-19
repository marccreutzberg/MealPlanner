using System.Text.Json.Serialization;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Offers;
using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.MealPlans;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Common.Meals;

/// <summary>
/// The household's recipes as the recipe collection shows them: when each was last eaten, whether it is planned, and
/// what it saves on the offers of the coming week. Shared by the recipe list and "foreslå ugen".
/// </summary>
public static class RecipeCatalog
{
    /// <param name="MainKeys">The main ingredients as compared between dishes ("same meat twice"); not sent.</param>
    /// <param name="IsSide">Tilbehør (a dressing or sauce): never suggested or put on a day.</param>
    public sealed record Card(int Id, string Name, int TotalMinutes, bool IsChildFriendly, bool IsBreadDay,
        List<string> MainIngredients, DateOnly? LastEaten, DateOnly? PlannedOn, decimal Saving, List<RecipeSavings.Hit> Offers,
        [property: JsonIgnore] List<string> MainKeys, bool IsSide = false);

    /// <param name="from">First day of the offer period; the period is seven days.</param>
    public static async Task<List<Card>> LoadAsync(AppDbContext db, int householdId, DateOnly from, DateOnly today,
        CancellationToken ct)
    {
        var recipes = await db.Recipes.AsNoTracking().Include(r => r.Ingredients)
            .Where(r => r.HouseholdId == householdId).ToListAsync(ct);
        var planDays = (await db.MealPlanEntries.Where(e => e.MealPlan.HouseholdId == householdId)
                .Select(e => new { e.RecipeId, e.Date }).ToListAsync(ct))
            .ToLookup(e => e.RecipeId, e => e.Date);
        var ingredientIds = recipes.SelectMany(r => r.Ingredients).Where(i => i.IngredientId != null)
            .Select(i => i.IngredientId!.Value).Distinct().ToList();
        var names = await db.Ingredients.Where(i => ingredientIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Name, ct);
        var pantry = await ManagePantry.LoadAsync(db, householdId, ct);
        var offers = await OfferLookup.LoadAsync(db, householdId, from, from.AddDays(6), ct);

        return [.. recipes.Select(r => ToCard(r, planDays[r.Id], names, pantry, offers, today))
            .OrderBy(c => c.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("da-DK"), true))];
    }

    public static Card ToCard(Recipe recipe, IEnumerable<DateOnly> planDays, IReadOnlyDictionary<int, string> ingredientNames,
        Pantry pantry, OfferLookup offers, DateOnly today)
    {
        var days = planDays.ToList();
        var saving = RecipeSavings.For(recipe.Ingredients.Select(i => new RecipeSavings.Line(i.Text, i.IngredientId,
            i.IngredientId is { } id ? ingredientNames.GetValueOrDefault(id) : null, i.IsMain)), offers, pantry);
        DateOnly? planned = days.Where(d => d >= today).Order().FirstOrDefault() is var next && next != default ? next : null;
        return new Card(recipe.Id, recipe.Name, recipe.TotalMinutes, recipe.IsChildFriendly, recipe.IsBreadDay,
            [.. recipe.MainIngredients.Select(i => i.Text)], Recipe.LastEaten(days, recipe.LastCookedOn, today), planned,
            saving.Saving, saving.Hits,
            [.. recipe.MainIngredients.Select(i => i.IngredientId is { } id && ingredientNames.TryGetValue(id, out var n)
                ? Pantry.Key(n) : Pantry.Key(i.Text)).Distinct()], recipe.IsSide);
    }
}
