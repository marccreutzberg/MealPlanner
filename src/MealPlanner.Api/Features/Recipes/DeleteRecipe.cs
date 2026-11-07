using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.Recipes;

/// <summary>
/// Removes a dish from the collection, and from every day of the meal plan it is on (past days lose it too, so it no
/// longer counts as eaten). Items already on the shopping list stay. DELETE /api/recipes/{id}.
/// </summary>
public static class DeleteRecipe
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapDelete("/api/recipes/{id:int}", async Task<Results<NoContent, NotFound>> (int id, ClaimsPrincipal user,
            AppDbContext db, CancellationToken ct) =>
        {
            var householdId = user.GetHouseholdId();
            var recipe = await db.Recipes.SingleOrDefaultAsync(r => r.Id == id && r.HouseholdId == householdId, ct);
            if (recipe is null) return TypedResults.NotFound();

            db.MealPlanEntries.RemoveRange(await db.MealPlanEntries.Where(e => e.RecipeId == id).ToListAsync(ct));
            db.Recipes.Remove(recipe);
            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        });
}
