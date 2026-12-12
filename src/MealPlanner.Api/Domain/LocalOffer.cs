namespace MealPlanner.Api.Domain;

/// <summary>
/// An offer in one local store that is not in the chain's national catalogue on Tjek (milk is always 7,99 in
/// REMA 1000 in Odder). Entered by hand and tied to one ingredient. <c>MaterializeLocalOffersJob</c> keeps one
/// <see cref="Offer"/> row per active local offer, so search, the shopping list and store selection see it like any
/// other offer. Shared reference data like <see cref="Offer"/>.
/// </summary>
public class LocalOffer
{
    /// <summary>A local offer nobody has confirmed for this long may have stopped.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromDays(30);

    /// <summary>A running offer is published this many days ahead, today included, and rolled forward every day.</summary>
    public const int RunningDays = 7;

    public int Id { get; set; }
    public int StoreId { get; set; }
    public Store Store { get; set; } = null!;
    public string Heading { get; set; } = "";
    public int IngredientId { get; set; }
    public Ingredient Ingredient { get; set; } = null!;

    /// <summary>The price for <see cref="BuyCount"/> pieces, as in <see cref="Offer.Price"/>.</summary>
    public decimal Price { get; set; }

    public int BuyCount { get; set; } = 1;

    /// <summary>The normal price of one piece, when known.</summary>
    public decimal? PrePrice { get; set; }

    /// <summary>First Danish day of the offer.</summary>
    public DateOnly ValidFrom { get; set; }

    /// <summary>Last Danish day of the offer; null while it runs until further notice.</summary>
    public DateOnly? ValidTo { get; set; }

    public DateTimeOffset CreatedUtc { get; set; }

    /// <summary>When someone last saw the price in the store.</summary>
    public DateTimeOffset LastConfirmedUtc { get; set; }

    /// <summary>Set when the offer was ended by hand or replaced by a newer one.</summary>
    public DateTimeOffset? EndedUtc { get; set; }

    public string? Note { get; set; }

    /// <summary>A price that never needs checking (milk is always 7,99): never stale.</summary>
    public bool IsPermanent { get; set; }

    public bool IsRunning => ValidTo is null;

    public bool IsEnded => EndedUtc is not null;

    /// <summary>Not ended and not past its last day. An offer that starts later is active too: it is upcoming.</summary>
    public bool IsActiveOn(DateOnly today) => !IsEnded && (ValidTo is not { } to || to >= today);

    public bool IsStale(DateTimeOffset now) => !IsPermanent && now - LastConfirmedUtc > StaleAfter;

    /// <summary>
    /// The days the offer row covers on <paramref name="today"/>: its own dates, or for a running offer the next
    /// <see cref="RunningDays"/> days from today (or from its first day, when that is later).
    /// </summary>
    public (DateOnly First, DateOnly Last) PublishedDays(DateOnly today)
    {
        if (ValidTo is { } to) return (ValidFrom, to);
        var first = ValidFrom > today ? ValidFrom : today;
        return (first, first.AddDays(RunningDays - 1));
    }

    public void Confirm(DateTimeOffset now) => LastConfirmedUtc = now;

    /// <returns>False when the offer had already ended.</returns>
    public bool End(DateTimeOffset now)
    {
        if (IsEnded) return false;
        EndedUtc = now;
        return true;
    }
}
