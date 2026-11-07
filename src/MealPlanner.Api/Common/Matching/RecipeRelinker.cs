using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Common.Matching;

/// <summary>
/// Recipe lines are matched to ingredients when the recipe is saved. When an ingredient is added later ("tun"), lines
/// saved before it are matched again. Only lines without an ingredient; a line already matched keeps its ingredient.
/// </summary>
public static class RecipeRelinker
{
    /// <summary>Matches the lines that have no ingredient. Returns how many got one.</summary>
    public static int Relink(IEnumerable<RecipeIngredient> lines, IngredientMatcher matcher)
    {
        var linked = 0;
        foreach (var line in lines.Where(l => l.IngredientId is null))
        {
            if (matcher.Match(line.Text).Cast<int?>().FirstOrDefault() is not { } id) continue;
            line.IngredientId = id;
            linked++;
        }
        return linked;
    }

    /// <summary>Relinks the household's recipe lines that have no ingredient. Saves.</summary>
    public static async Task<int> RelinkAsync(AppDbContext db, int householdId, CancellationToken ct)
    {
        var matcher = await IngredientMatcher.LoadAsync(db, householdId, ct);
        var lines = await db.RecipeIngredients
            .Where(l => l.IngredientId == null && l.Recipe.HouseholdId == householdId)
            .ToListAsync(ct);
        var linked = Relink(lines, matcher);
        if (linked > 0) await db.SaveChangesAsync(ct);
        return linked;
    }
}
