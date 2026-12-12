using System.Globalization;
using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Common.Search;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.Offers;

/// <summary>
/// The shared and the household's own ingredients with their keywords and exclusions and what uses them, so Claude
/// can look before adding one (no more Skæreost next to Skiveost). GET /api/ingredients and list_ingredients.
/// </summary>
public static class ListIngredients
{
    /// <param name="Text">Fuzzy filter on the name and the keywords.</param>
    public sealed record Query(string? Text = null);

    /// <param name="IsShared">Shared reference data (all households), not the household's own.</param>
    /// <param name="OffersThisWeek">Offers in the household's stores valid on one of the next seven days.</param>
    /// <param name="RecipeLines">The household's recipe lines matched to it.</param>
    /// <param name="Conflicts">Words that are both a keyword and an exclusion.</param>
    public sealed record IngredientDto(int Id, string Name, string Category, bool IsShared, List<string> Keywords,
        List<string> Exclusions, List<string> OfferExclusions, int OffersThisWeek, int RecipeLines, int ActiveLocalOffers,
        List<string> Conflicts);

    public sealed record Response(int Total, List<IngredientDto> Ingredients);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/ingredients", async (string? text, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                (await handler.HandleAsync(new Query(text), user.GetHouseholdId(), ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db, TimeProvider clock)
    {
        private static readonly StringComparer DanishOrder = StringComparer.Create(CultureInfo.GetCultureInfo("da-DK"), true);

        public async Task<Result<Response>> HandleAsync(Query query, int householdId, CancellationToken ct)
        {
            var ingredients = await db.Ingredients.AsNoTracking()
                .Include(i => i.Category).Include(i => i.Aliases)
                .Where(i => i.HouseholdId == null || i.HouseholdId == householdId)
                .ToListAsync(ct);

            var text = query.Text?.Trim();
            if (!string.IsNullOrEmpty(text))
                ingredients = [.. ingredients.Where(i => FuzzySearch.Score(text, i.Name) > 0
                    || i.Aliases.Any(a => !a.IsExclusion && FuzzySearch.Score(text, a.Text) > 0))];

            var today = DanishTime.Today(clock);
            var start = DanishTime.StartOf(today);
            var end = DanishTime.StartOf(today.AddDays(7));
            var storeIds = db.HouseholdStores.Where(h => h.HouseholdId == householdId && h.IsActive).Select(h => h.StoreId);
            var offers = await db.OfferIngredients
                .Where(x => storeIds.Contains(x.Offer.StoreId) && x.Offer.ValidFrom < end && x.Offer.ValidTo > start)
                .GroupBy(x => x.IngredientId).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
            var lines = await db.RecipeIngredients
                .Where(l => l.IngredientId != null && l.Recipe.HouseholdId == householdId)
                .GroupBy(l => l.IngredientId!.Value).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
            var locals = await db.LocalOffers
                .Where(l => l.EndedUtc == null && (l.ValidTo == null || l.ValidTo >= today))
                .GroupBy(l => l.IngredientId).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

            var list = ingredients
                .OrderBy(i => i.Name, DanishOrder)
                .Select(i => new IngredientDto(i.Id, i.Name, i.Category.Name, i.HouseholdId is null,
                    IngredientWords.Keywords(i.Aliases), IngredientWords.Exclusions(i.Aliases),
                    IngredientWords.OfferExclusions(i.Aliases), offers.GetValueOrDefault(i.Id), lines.GetValueOrDefault(i.Id),
                    locals.GetValueOrDefault(i.Id), IngredientWords.Conflicts(i.Aliases)))
                .ToList();
            return new Response(list.Count, list);
        }
    }
}
