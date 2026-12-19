using System.Security.Claims;
using System.Text.Json.Serialization;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Lists;
using MealPlanner.Api.Common.Offers;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.ShoppingList;

/// <summary>
/// The offers valid today that fit a list item, to choose between ("skyr": the small cup or the 1 kg tub). Cheapest per
/// kilo or litre first; offers without a known unit price last, cheapest first.
/// GET /api/shopping-list/items/{id}/offers and get_item_offers.
/// </summary>
public static class GetItemOffers
{
    [JsonConverter(typeof(JsonStringEnumConverter<ChoiceKind>))]
    public enum ChoiceKind
    {
        /// <summary>The app picks: the cheapest offer, in the flagged store if there is one.</summary>
        Automatic,
        /// <summary>An offer chosen by hand.</summary>
        Offer,
        /// <summary>"Intet tilbud" chosen by hand.</summary>
        NoOffer,
    }

    /// <param name="Price">What one piece costs the household: the app or member price when there is one.</param>
    /// <param name="Size">The package size as written in the offer ("1 kg", "125-150 g").</param>
    /// <param name="UnitPrice">Price per kilo or litre (<paramref name="UnitPriceUnit"/>), from the offer text or worked out from the size.</param>
    /// <param name="IsCurrent">The offer the item uses now, chosen by hand or automatically.</param>
    /// <param name="CatalogLink">The offer in its catalogue on eTilbudsavis, when the feed named one.</param>
    public sealed record Alternative(int OfferId, int StoreId, string Store, string StoreColor, string Heading,
        string? Description, decimal Price, string? AppLabel, bool RequiresAppOrMembership, int BuyCount, string? Size,
        decimal? UnitPrice, string? UnitPriceUnit, DateOnly? FirstValidDay, DateOnly LastValidDay, bool IsEverydayPrice,
        bool IsCurrent, string? CatalogLink);

    /// <param name="StoreId">The store the item is flagged to, or null when the app chooses.</param>
    /// <param name="OtherOffers">Offers for the item that its variant leaves out ("rugbrød Schulstad": MADVÆRKET), in
    /// the same order. Empty when the item has no variant.</param>
    public sealed record Response(int ItemId, string Name, string? Quantity, string? Variant, ChoiceKind Choice,
        int? StoreId, List<Alternative> Offers, List<Alternative> OtherOffers);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/shopping-list/items/{id:int}/offers", async (int id, ClaimsPrincipal user, Handler handler,
            CancellationToken ct) => (await handler.HandleAsync(id, user.GetHouseholdId(), ct)).ToHttpResult());

    public sealed class Handler(AppDbContext db, TimeProvider clock)
    {
        public async Task<Result<Response>> HandleAsync(int itemId, int householdId, CancellationToken ct)
        {
            var item = await db.ShoppingListItems.AsNoTracking()
                .SingleOrDefaultAsync(i => i.Id == itemId && i.ShoppingList.HouseholdId == householdId, ct);
            if (item is null) return Error.NotFound($"Item {itemId} is not on the shopping list");

            var offers = await OfferLookup.LoadAsync(db, householdId, DanishTime.Today(clock), ct);
            return Build(item, offers, await StoreColorsAsync(db, householdId, ct));
        }
    }

    public static async Task<Dictionary<int, string>> StoreColorsAsync(AppDbContext db, int householdId, CancellationToken ct) =>
        (await ShoppingListViews.LoadStoresAsync(db, householdId, ct)).ToDictionary(s => s.Id, s => s.Color);

    public static Response Build(ShoppingListItem item, OfferLookup offers, IReadOnlyDictionary<int, string> storeColors)
    {
        var choice = OfferChoice.Of(item, offers);
        var candidates = OfferChoice.Candidates(item, offers, choice);
        var current = choice.NoOffer ? null
            : choice.Offer ?? (choice.StoreId is { } flagged
                ? candidates.FirstOrDefault(o => o.StoreId == flagged)
                : candidates.FirstOrDefault());
        var kind = choice.Offer is not null ? ChoiceKind.Offer : choice.NoOffer ? ChoiceKind.NoOffer : ChoiceKind.Automatic;

        var others = item.Variant is null ? []
            : offers.ForItem(item.IngredientId, item.Name, null, item.Quantity).Where(o => candidates.All(c => c.Id != o.Id));

        return new Response(item.Id, item.Name, item.Quantity, item.Variant, kind, choice.StoreId,
            Alternatives(candidates), Alternatives(others));

        List<Alternative> Alternatives(IEnumerable<OfferLookup.CurrentOffer> list) => list
            .OrderBy(o => o.UnitPrice is null)
            .ThenBy(o => o.UnitPrice)
            .ThenBy(o => o.EffectivePrice)
            .Select(o => new Alternative(o.Id, o.StoreId, o.StoreName, storeColors.GetValueOrDefault(o.StoreId, ""), o.Heading,
                o.Description, o.EffectivePrice, o.AppLabel, o.RequiresAppOrMembership, o.BuyCount, o.SizeText,
                o.UnitPrice, o.UnitPriceUnit, o.FirstValidDay, o.LastValidDay, o.IsEverydayPrice, o.Id == current?.Id,
                o.CatalogLink))
            .ToList();
    }
}
