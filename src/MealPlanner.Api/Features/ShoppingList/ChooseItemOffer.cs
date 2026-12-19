using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Lists;
using MealPlanner.Api.Common.Offers;
using MealPlanner.Api.Common.Realtime;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Common.Trips;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.ShoppingList;

/// <summary>
/// Chooses the item's offer by hand: one of its alternatives, "intet tilbud" or back to automatic. The choice holds
/// until the offer runs out; on the active trip the item moves to the chosen offer's store at once.
/// PUT /api/shopping-list/items/{id}/offer and choose_item_offer.
/// </summary>
public static class ChooseItemOffer
{
    /// <param name="OfferId">The offer to use; any offer valid today in the household's stores.</param>
    /// <param name="NoOffer">"Intet tilbud": stay in the item's store without an offer. Ignored with an offer id.</param>
    /// <param name="RememberBrand">With an offer: its brand becomes the item's variant and is remembered for the next
    /// time the item is added ("rugbrød: Schulstad").</param>
    /// <remarks>Neither: back to the automatic choice.</remarks>
    public sealed record Command(int ItemId, int? OfferId = null, bool NoOffer = false, bool RememberBrand = false);

    public sealed record Body(int? OfferId = null, bool NoOffer = false, bool RememberBrand = false);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPut("/api/shopping-list/items/{id:int}/offer", async (int id, Body body, ClaimsPrincipal user, Handler handler,
            CancellationToken ct) =>
            (await handler.HandleAsync(new Command(id, body.OfferId, body.NoOffer, body.RememberBrand), user.GetHouseholdId(), ct))
                .ToHttpResult());

    /// <summary>
    /// The offer's brand ("SCHULSTAD Rugbrød…" → "Schulstad") becomes the item's variant and the household's standing
    /// one. An offer that already fits the item's variant keeps that variant ("rigtigt smør, ikke smørbar" is not
    /// swapped for "Lurpak") and remembers it. An offer without a recognisable brand changes nothing. Does not save.
    /// </summary>
    public static async Task RememberBrandAsync(AppDbContext db, int householdId, ShoppingListItem item,
        OfferLookup.CurrentOffer offer, OfferLookup offers, CancellationToken ct)
    {
        var fitsVariant = item.Variant is not null
            && offers.ForItem(item.IngredientId, item.Name, item.Variant, item.Quantity).Any(o => o.Id == offer.Id);
        var variant = fitsVariant ? item.Variant : VariantMemory.BrandOf(offer.Heading, item.Name);
        if (variant is null) return;
        item.Variant = variant;
        await VariantMemory.RememberAsync(db, householdId, item.Name, variant, ct);
    }

    public sealed class Handler(AppDbContext db, TripService trips, ListNotifier notifier, TimeProvider clock)
    {
        public async Task<Result<GetItemOffers.Response>> HandleAsync(Command c, int householdId, CancellationToken ct)
        {
            var item = await db.ShoppingListItems
                .SingleOrDefaultAsync(i => i.Id == c.ItemId && i.ShoppingList.HouseholdId == householdId, ct);
            if (item is null) return Error.NotFound($"Item {c.ItemId} is not on the shopping list");
            if (item.IsBought) return Error.Invalid($"Item {c.ItemId} is already bought");

            var offers = await OfferLookup.LoadAsync(db, householdId, DanishTime.Today(clock), ct);
            if (c.OfferId is { } offerId)
            {
                var offer = offers.Find(offerId);
                if (offer is null) return Error.Invalid($"Offer {offerId} is not valid today in the household's stores");
                item.SelectOffer(offer.Id, offer.StoreId);
                if (c.RememberBrand) await RememberBrandAsync(db, householdId, item, offer, offers, ct);
            }
            else if (c.NoOffer)
            {
                // Stays where it would be bought now: its flag, the store the trip put it in, else the home store.
                var storeId = OfferChoice.Of(item, offers).StoreId
                    ?? await db.ShoppingTripItems
                        .Where(t => t.ShoppingListItemId == item.Id && t.Trip.FinishedAt == null)
                        .Select(t => (int?)t.StoreId).FirstOrDefaultAsync(ct)
                    ?? item.PlannedStoreId
                    ?? await db.HouseholdStores.Where(h => h.HouseholdId == householdId && h.IsHomeStore)
                        .Select(h => (int?)h.StoreId).FirstOrDefaultAsync(ct);
                if (storeId is not { } store) return Error.Invalid("The household has no home store");
                item.SelectNoOffer(store);
            }
            else if (item.HasOfferChoice)
            {
                item.ClearFlag();
            }

            await db.SaveChangesAsync(ct);
            await trips.FollowOfferChoiceAsync(householdId, item, ct);
            await notifier.ListChangedAsync(householdId, ct);

            return GetItemOffers.Build(item, offers, await GetItemOffers.StoreColorsAsync(db, householdId, ct));
        }
    }
}
