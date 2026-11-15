using MealPlanner.Api.Common.Offers;
using MealPlanner.Api.Domain;

namespace MealPlanner.Api.Common.Trips;

/// <summary>Translates between list items, the store planner and trip items. Pure; no database.</summary>
public static class TripPlanner
{
    /// <summary>
    /// A list item for <see cref="StoreSelector"/>. An item moved by hand acts as flagged to the store it was moved to,
    /// so redistribution leaves it there. An offer (or "intet tilbud") chosen by hand holds in its own store.
    /// </summary>
    public static StoreSelector.Item ToPlannerItem(ShoppingListItem item, OfferLookup offers, int? keepAtStoreId)
    {
        var choice = OfferChoice.Of(item, offers);
        var flagged = keepAtStoreId ?? choice.StoreId;
        var chosenHere = flagged is not null && flagged == choice.StoreId;
        return new(item.Id, item.Name, item.Variant, item.Quantity, item.Tag, flagged, item.IsBought,
            [.. OfferChoice.Candidates(item, offers, choice).Select(o => o.ToPlannerOffer())],
            ChosenOfferId: chosenHere ? choice.Offer?.Id : null, NoOffer: chosenHere && choice.NoOffer);
    }

    /// <summary>Places a trip item where the planner put it, with the offer known now.</summary>
    public static void Apply(ShoppingTripItem target, StoreSelector.PlannedItem planned, int storeId, bool byHand) =>
        target.PlaceAt(storeId, planned.Offer?.Id, planned.Offer?.Heading, planned.Offer?.EffectivePrice, planned.Count,
            planned.Offer?.LastValidDay, byHand, planned.Offer?.AppLabel);
}
