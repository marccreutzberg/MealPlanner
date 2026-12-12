using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Meals;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.Recipes;

/// <summary>
/// The household's recipe collection: each dish with when it was last eaten, its next day on the plan and what it
/// saves on the coming week's offers. GET /api/recipes. One whole recipe, every line and the method:
/// GET /api/recipes/{id} and get_recipe.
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

        app.MapGet("/api/recipes/{id:int}", async (int id, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
            (await handler.GetOneAsync(id, null, user.GetHouseholdId(), ct)).ToHttpResult());
    }

    public sealed class Handler(AppDbContext db)
    {
        /// <summary>One of the household's recipes by id, or else by exact name (case ignored).</summary>
        public async Task<Result<RecipeViews.RecipeDto>> GetOneAsync(int? id, string? name, int householdId,
            CancellationToken ct)
        {
            var wanted = name?.Trim();
            if (id is null && string.IsNullOrEmpty(wanted)) return Error.Invalid("Give a recipe id or name");

            var recipes = db.Recipes.AsNoTracking().Include(r => r.Ingredients).Where(r => r.HouseholdId == householdId);
            var recipe = id is { } recipeId
                ? await recipes.SingleOrDefaultAsync(r => r.Id == recipeId, ct)
                : (await recipes.ToListAsync(ct)).FirstOrDefault(r =>
                    string.Equals(r.Name, wanted, StringComparison.OrdinalIgnoreCase));
            if (recipe is null)
                return Error.NotFound(id is { } missing
                    ? $"Recipe {missing} does not exist"
                    : $"No recipe named '{wanted}'. Use get_recipes to see them.");

            var ids = recipe.Ingredients.Where(i => i.IngredientId != null).Select(i => i.IngredientId!.Value).ToList();
            var names = await db.Ingredients.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Name, ct);
            return RecipeViews.ToDto(recipe, names);
        }
    }
}
