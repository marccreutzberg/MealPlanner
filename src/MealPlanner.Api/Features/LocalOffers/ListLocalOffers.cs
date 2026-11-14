using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.LocalOffers;

/// <summary>
/// The local offers in the household's stores, stale ones (not confirmed for 30 days) first. Used by
/// GET /api/local-offers and list_local_offers.
/// </summary>
public static class ListLocalOffers
{
    /// <param name="Store">Part of a chain name.</param>
    /// <param name="IncludeEnded">Also offers that were ended or have passed their last day.</param>
    public sealed record Query(string? Store = null, bool IncludeEnded = false);

    public sealed record Response(int Total, int Stale, List<LocalOfferDto> Offers);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/local-offers", async (string? store, bool? includeEnded, ClaimsPrincipal user, Handler handler,
                CancellationToken ct) =>
            (await handler.HandleAsync(new Query(store, includeEnded ?? false), user.GetHouseholdId(), ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db, TimeProvider clock)
    {
        public async Task<Result<Response>> HandleAsync(Query query, int householdId, CancellationToken ct)
        {
            var now = clock.GetUtcNow();
            var today = DanishTime.Today(clock);
            var storeIds = db.HouseholdStores
                .Where(h => h.HouseholdId == householdId && h.IsActive)
                .Select(h => h.StoreId);

            var offers = db.LocalOffers.AsNoTracking()
                .Include(l => l.Store).Include(l => l.Ingredient)
                .Where(l => storeIds.Contains(l.StoreId));
            if (!query.IncludeEnded)
                offers = offers.Where(l => l.EndedUtc == null && (l.ValidTo == null || l.ValidTo >= today));

            var store = query.Store?.Trim();
            var list = (await offers.ToListAsync(ct))
                .Where(l => string.IsNullOrEmpty(store) || l.Store.Name.Contains(store, StringComparison.OrdinalIgnoreCase))
                .Select(l => LocalOfferDto.From(l, now))
                .OrderByDescending(o => o.IsStale)
                .ThenBy(o => o.IsEnded)
                .ThenBy(o => o.Ingredient, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("da-DK"), true))
                .ThenBy(o => o.Store)
                .ToList();

            return new Response(list.Count, list.Count(o => o.IsStale), list);
        }
    }
}
