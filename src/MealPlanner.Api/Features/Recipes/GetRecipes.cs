using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Meals;
using MealPlanner.Api.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.Recipes;

/// <summary>
/// The household's recipe collection: each dish with when it was last eaten, its next day on the plan and what it
/// saves on the coming week's offers. GET /api/recipes and GET /api/recipes/{id}.
/// </summary>
public static class GetRecipes
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/recipes", async (ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var today = DanishTime.Today(clock);
            return TypedResults.Ok(await RecipeCatalog.LoadAsync(db, user.GetHouseholdId(), today, today, ct));
        });

        app.MapGet("/api/recipes/{id:int}", async Task<Results<Ok<RecipeViews.RecipeDto>, NotFound>> (int id,
            ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var householdId = user.GetHouseholdId();
            var recipe = await db.Recipes.AsNoTracking().Include(r => r.Ingredients)
                .SingleOrDefaultAsync(r => r.Id == id && r.HouseholdId == householdId, ct);
            if (recipe is null) return TypedResults.NotFound();

            var ids = recipe.Ingredients.Where(i => i.IngredientId != null).Select(i => i.IngredientId!.Value).ToList();
            var names = await db.Ingredients.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Name, ct);
            return TypedResults.Ok(RecipeViews.ToDto(recipe, names));
        });
    }
}
