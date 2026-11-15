using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Common.Offers;

/// <summary>
/// What a list item's store flag means today. An offer chosen by hand pins the item to that offer, also when matching
/// would pick another; once the offer is no longer valid the item is treated as unflagged (automatic choice) until
/// the daily clean-up clears it. "Intet tilbud" keeps the store but no offer.
/// </summary>
/// <param name="StoreId">The store the item is flagged to today, or null for the automatic choice.</param>
/// <param name="Offer">The offer chosen by hand, when it is valid today.</param>
/// <param name="NoOffer">"Intet tilbud" was chosen.</param>
public readonly record struct OfferChoice(int? StoreId, OfferLookup.CurrentOffer? Offer, bool NoOffer)
{
    public static OfferChoice Of(ShoppingListItem item, OfferLookup offers)
    {
        if (item.FlagSource == StoreFlagSource.Offer)
            return item.OfferId is { } id && offers.Find(id) is { } offer ? new(offer.StoreId, offer, false) : default;
        return new(item.FlaggedStoreId, null, item.FlagSource == StoreFlagSource.NoOffer);
    }

    /// <summary>The offers that fit the item, cheapest first, with the chosen offer in front when matching left it out.</summary>
    public static List<OfferLookup.CurrentOffer> Candidates(ShoppingListItem item, OfferLookup offers, OfferChoice choice)
    {
        var matched = offers.ForItem(item.IngredientId, item.Name, item.Variant, item.Quantity);
        return choice.Offer is { } chosen && matched.All(o => o.Id != chosen.Id) ? [chosen, .. matched] : matched;
    }

    /// <summary>
    /// Daily clean-up: items whose chosen offer is no longer valid on <paramref name="today"/> go back to the automatic
    /// choice. Saves; returns the number of items changed.
    /// </summary>
    public static async Task<int> DropExpiredAsync(AppDbContext db, DateOnly today, CancellationToken ct)
    {
        var items = await db.ShoppingListItems
            .Where(i => !i.IsBought && i.FlagSource == StoreFlagSource.Offer)
            .ToListAsync(ct);
        if (items.Count == 0) return 0;

        var start = DanishTime.StartOf(today);
        var end = DanishTime.StartOf(today.AddDays(1));
        var chosenIds = items.Where(i => i.OfferId != null).Select(i => i.OfferId!.Value).Distinct().ToList();
        var valid = (await db.Offers
            .Where(o => chosenIds.Contains(o.Id) && o.ValidFrom < end && o.ValidTo > start)
            .Select(o => o.Id)
            .ToListAsync(ct)).ToHashSet();

        var dropped = items.Count(i => i.DropExpiredOffer(valid.Contains));
        if (dropped > 0) await db.SaveChangesAsync(ct);
        return dropped;
    }
}
