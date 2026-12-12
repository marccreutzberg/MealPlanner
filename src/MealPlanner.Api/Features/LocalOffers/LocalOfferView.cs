using MealPlanner.Api.Domain;

namespace MealPlanner.Api.Features.LocalOffers;

/// <summary>A local offer as the endpoints and MCP tools return it.</summary>
/// <param name="ValidTo">Null while the offer runs until further notice.</param>
/// <param name="IsStale">Nobody has confirmed the price for more than 30 days; it may have stopped.</param>
/// <param name="IsPermanent">A price that never needs checking; never stale.</param>
public sealed record LocalOfferDto(
    int Id, string Store, string Heading, string Ingredient, decimal Price, int BuyCount, decimal PiecePrice,
    decimal? PrePrice, DateOnly ValidFrom, DateOnly? ValidTo, bool IsRunning, bool IsEnded,
    DateTimeOffset LastConfirmedUtc, int DaysSinceConfirmed, bool IsStale, DateTimeOffset? EndedUtc, string? Note,
    bool IsPermanent)
{
    /// <param name="offer">Loaded with <see cref="LocalOffer.Store"/> and <see cref="LocalOffer.Ingredient"/>.</param>
    public static LocalOfferDto From(LocalOffer offer, DateTimeOffset now) => new(
        offer.Id, offer.Store.Name, offer.Heading, offer.Ingredient.Name, offer.Price, offer.BuyCount,
        OfferPricing.PerPiece(offer.Price, offer.BuyCount), offer.PrePrice, offer.ValidFrom, offer.ValidTo,
        offer.IsRunning, offer.IsEnded, offer.LastConfirmedUtc, (int)(now - offer.LastConfirmedUtc).TotalDays,
        !offer.IsEnded && offer.IsStale(now), offer.EndedUtc, offer.Note, offer.IsPermanent);
}
