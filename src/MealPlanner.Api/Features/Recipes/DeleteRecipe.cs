using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Results;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.Recipes;

/// <summary>
/// Removes a dish from the collection, and from every day of the meal plan it is on (past days lose it too, so it no
/// longer counts as eaten). Items already on the shopping list stay. DELETE /api/recipes/{id} and delete_recipe.
/// </summary>
public static class DeleteRecipe
{
    /// <param name="DaysRemoved">Meal plan days the dish was taken off.</param>
    public sealed record Response(int Id, string Name, int DaysRemoved);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapDelete("/api/recipes/{id:int}", async Task<Results<NoContent, NotFound>> (int id, ClaimsPrincipal user,
            Handler handler, CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(id, user.GetHouseholdId(), ct);
            return result.IsSuccess ? TypedResults.NoContent() : TypedResults.NotFound();
        });

    public sealed class Handler(AppDbContext db)
    {
        public async Task<Result<Response>> HandleAsync(int id, int householdId, CancellationToken ct)
        {
            var recipe = await db.Recipes.SingleOrDefaultAsync(r => r.Id == id && r.HouseholdId == householdId, ct);
            if (recipe is null) return Error.NotFound($"Recipe {id} does not exist");

            var days = await db.MealPlanEntries.Where(e => e.RecipeId == id).ToListAsync(ct);
            db.MealPlanEntries.RemoveRange(days);
            db.Recipes.Remove(recipe);
            await db.SaveChangesAsync(ct);
            return new Response(id, recipe.Name, days.Count);
        }
    }
}
