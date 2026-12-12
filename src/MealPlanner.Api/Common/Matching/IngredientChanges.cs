using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Common.Matching;

/// <summary>What every change to an ingredient's words, or to the ingredients themselves, shares.</summary>
public static class IngredientChanges
{
    /// <summary>The household's or a shared ingredient by name, ignoring case, with its keywords and exclusions.</summary>
    public static async Task<Result<Ingredient>> FindAsync(AppDbContext db, string? name, int householdId, CancellationToken ct)
    {
        var wanted = name?.Trim() ?? "";
        var ingredient = (await db.Ingredients.Include(i => i.Aliases)
                .Where(i => i.HouseholdId == null || i.HouseholdId == householdId).ToListAsync(ct))
            .FirstOrDefault(i => string.Equals(i.Name, wanted, StringComparison.OrdinalIgnoreCase));
        return ingredient is null
            ? Error.NotFound($"Unknown ingredient '{wanted}'. Use list_ingredients to see the names.")
            : ingredient;
    }

    /// <summary>
    /// Matches the offers again and links the household's recipe lines that have no ingredient. Call after saving.
    /// </summary>
    public static async Task<(int OffersRematched, int RecipeLinesLinked)> AfterChangeAsync(AppDbContext db, int householdId,
        CancellationToken ct)
    {
        var rematch = await OfferRematcher.RematchAllAsync(db, ct);
        var linked = await RecipeRelinker.RelinkAsync(db, householdId, ct);
        return (rematch.Changed, linked);
    }
}
