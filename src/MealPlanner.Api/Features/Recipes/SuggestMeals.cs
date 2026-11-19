using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Meals;
using MealPlanner.Api.Common.Offers;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.MealPlans;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.Recipes;

/// <summary>
/// Suggests dishes from the household's recipes ranked by the offers in the coming week (spec 5.3), each with the
/// store and offer price of its main ingredients. GET /api/recipes/suggestions and suggest_meals.
/// </summary>
public static class SuggestMeals
{
    public sealed record Query(int Count = 5, bool? ChildFriendly = null, int? MaxMinutes = null, DateOnly? From = null);

    public sealed record MainDto(string Text, string? Ingredient, string? Store, decimal? Price, string? OfferHeading,
        DateOnly? LastValidDay);

    /// <param name="Saving">Estimated saving in kroner on the period's offers, basics left out.</param>
    /// <param name="LastEaten">The last day the household had the dish, or null when never.</param>
    public sealed record Suggestion(int RecipeId, string Name, int TotalMinutes, bool IsChildFriendly, decimal Score,
        int MainsOnOffer, int Mains, decimal OfferTotal, List<MainDto> MainIngredients, decimal Saving = 0,
        DateOnly? LastEaten = null);

    public sealed record Response(DateOnly From, DateOnly To, int RecipesConsidered, List<Suggestion> Suggestions);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/recipes/suggestions", async (int? count, bool? childFriendly, int? maxMinutes, DateOnly? from,
                ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
            (await handler.HandleAsync(new Query(count ?? 5, childFriendly, maxMinutes, from), user.GetHouseholdId(), ct))
            .ToHttpResult());

    public sealed class Handler(AppDbContext db, TimeProvider clock)
    {
        public async Task<Result<Response>> HandleAsync(Query q, int householdId, CancellationToken ct)
        {
            if (q.Count is < 1 or > 30) return Error.Invalid("count must be between 1 and 30");
            var today = DanishTime.Today(clock);
            var from = q.From ?? today;
            var to = from.AddDays(6);

            var repeatAfterDays = await db.Households.Where(h => h.Id == householdId).Select(h => h.RepeatAfterDays).SingleAsync(ct);
            var planDays = (await db.MealPlanEntries.Where(e => e.MealPlan.HouseholdId == householdId)
                    .Select(e => new { e.RecipeId, e.Date }).ToListAsync(ct))
                .ToLookup(e => e.RecipeId, e => e.Date);

            var recipes = (await db.Recipes.AsNoTracking().Include(r => r.Ingredients)
                    .Where(r => r.HouseholdId == householdId && !r.IsBreadDay && !r.IsSide)
                    .Where(r => q.ChildFriendly != true || r.IsChildFriendly)
                    .Where(r => q.MaxMinutes == null || r.TotalMinutes <= q.MaxMinutes)
                    .ToListAsync(ct))
                .Select(r => (Recipe: r, LastEaten: Recipe.LastEaten(planDays[r.Id], r.LastCookedOn, today)))
                .Where(x => x.LastEaten is null || x.LastEaten <= today.AddDays(-repeatAfterDays))
                .ToList();

            var offers = await OfferLookup.LoadAsync(db, householdId, from, to, ct);
            var homeStoreId = await db.HouseholdStores.Where(h => h.HouseholdId == householdId && h.IsHomeStore)
                .Select(h => (int?)h.StoreId).FirstOrDefaultAsync(ct);
            var ingredientNames = await db.Ingredients.ToDictionaryAsync(i => i.Id, i => i.Name, ct);
            var pantry = await ManagePantry.LoadAsync(db, householdId, ct);
            var byId = recipes.ToDictionary(x => x.Recipe.Id);

            var ranked = MealScorer.Rank(recipes.Select(x => x.Recipe).Select(r => new MealScorer.Candidate(r.Id, r.Name,
                r.TotalMinutes, r.IsChildFriendly,
                [.. r.MainIngredients.Select(m => new MealScorer.Main(m.Text,
                    m.IngredientId is { } id ? ingredientNames.GetValueOrDefault(id) : null,
                    [.. offers.ForItem(m.IngredientId, m.Text, null).Select(o => new MealScorer.Offer(
                        o.Id, o.StoreName, o.Heading, o.Price, o.LastValidDay, o.StoreId == homeStoreId))]))])));

            // The saving in kroner decides (what the family asked for); the share of mains on offer breaks a tie.
            var suggestions = ranked.Select(s =>
            {
                var (recipe, lastEaten) = byId[s.Recipe.RecipeId];
                var saving = RecipeSavings.For(recipe.Ingredients.Select(i => new RecipeSavings.Line(i.Text, i.IngredientId,
                    i.IngredientId is { } id ? ingredientNames.GetValueOrDefault(id) : null, i.IsMain)), offers, pantry);
                return new Suggestion(s.Recipe.RecipeId, s.Recipe.Name, s.Recipe.TotalMinutes, s.Recipe.IsChildFriendly,
                    s.Score, s.OnOffer, s.Mains.Count, s.OfferTotal,
                    [.. s.Mains.Select(m => new MainDto(m.Text, m.Ingredient, m.BestOffer?.Store, m.BestOffer?.Price,
                        m.BestOffer?.Heading, m.BestOffer?.LastValidDay))],
                    saving.Saving, lastEaten);
            }).OrderByDescending(s => s.Saving).ThenByDescending(s => s.Score).ToList();

            return new Response(from, to, recipes.Count, [.. suggestions.Take(q.Count)]);
        }
    }
}
