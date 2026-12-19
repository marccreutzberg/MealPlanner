using System.Globalization;
using System.Text.RegularExpressions;

namespace MealPlanner.Api.Domain;

/// <summary>Where an offer row comes from.</summary>
public enum OfferSource
{
    /// <summary>The chains' catalogues, fetched by <c>FetchOffersJob</c>.</summary>
    Tjek,
    /// <summary>A <see cref="LocalOffer"/> entered by hand, written by <c>MaterializeLocalOffersJob</c>.</summary>
    Local,
}

/// <summary>
/// An offer in a chain. Shared reference data. Tjek offers are identified by the Tjek offer id; local offers by
/// their <see cref="LocalOffer"/>, and only the job that writes a source ever changes or deletes its rows.
/// </summary>
public partial class Offer
{
    // Lidl's "Fast lav pris" runs for months; Kvickly's Christmas menus run ~12 weeks and are still campaigns.
    private static readonly TimeSpan EverydayPriceMinimumRun = TimeSpan.FromDays(120);

    public int Id { get; set; }
    public OfferSource Source { get; set; } = OfferSource.Tjek;

    /// <summary>Set for <see cref="OfferSource.Tjek"/> offers only.</summary>
    public string? TjekId { get; set; }

    /// <summary>The offer in its catalogue on eTilbudsavis; Tjek offers only, and only when the feed names one.</summary>
    public string? CatalogLink { get; set; }

    /// <summary>Set for <see cref="OfferSource.Local"/> offers only.</summary>
    public int? LocalOfferId { get; set; }
    public LocalOffer? LocalOffer { get; set; }

    public int StoreId { get; set; }
    public Store Store { get; set; } = null!;
    public string Heading { get; set; } = "";
    public string? Description { get; set; }
    /// <summary>The price as printed, for <see cref="BuyCount"/> pieces ("2 for 15" is 15).</summary>
    public decimal Price { get; set; }

    /// <summary>The normal price of one piece: Tjek's pre-price, or the normal price written in the offer text.</summary>
    public decimal? PrePrice { get; set; }

    /// <summary>How many pieces <see cref="Price"/> buys: 2 for "2 for 15", 1 for an ordinary offer.</summary>
    public int BuyCount { get; set; } = 1;

    /// <summary>The price with the chain's app or membership (Lidl Plus, Netto+, Coop); null when there is none.</summary>
    public decimal? AppPrice { get; set; }

    public DateTimeOffset ValidFrom { get; set; }
    public DateTimeOffset ValidTo { get; set; }

    /// <summary>Everyday price (e.g. Lidl "Fast lav pris"), not a campaign. Used as normal price for the item.</summary>
    public bool IsEverydayPrice { get; set; }

    public bool RequiresAppOrMembership { get; set; }
    public int? MaxPerCustomer { get; set; }

    /// <summary>Price per kilo or litre (<see cref="UnitPriceUnit"/>), parsed once when the offer is written.</summary>
    public decimal? UnitPrice { get; set; }

    /// <summary>"kg" or "l"; null with <see cref="UnitPrice"/>.</summary>
    public string? UnitPriceUnit { get; set; }

    /// <summary>Set when a person mapped the offer; the fetch job never overwrites the mapping.</summary>
    public bool IsManuallyMapped { get; set; }

    public List<OfferIngredient> Ingredients { get; set; } = [];

    public DateOnly FirstValidDay => FirstDay(ValidFrom);

    public DateOnly LastValidDay => LastDay(ValidTo);

    /// <summary>The Danish day an offer starts, for queries that read <see cref="ValidFrom"/> without the entity.</summary>
    public static DateOnly FirstDay(DateTimeOffset validFrom) => DanishTime.ToDate(validFrom);

    /// <summary>
    /// The last Danish day of an offer. Tjek ends offers at 23:59:59 local time, the spec describes local midnight;
    /// one second back covers both.
    /// </summary>
    public static DateOnly LastDay(DateTimeOffset validTo) => DanishTime.ToDate(validTo.AddSeconds(-1));

    /// <summary>Copies the fetched values and derives the conditions written in the offer text.</summary>
    public void Update(string heading, string? description, decimal price, decimal? prePrice,
        DateTimeOffset validFrom, DateTimeOffset validTo)
    {
        Heading = heading.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        PrePrice = prePrice;
        ValidFrom = validFrom;
        ValidTo = validTo;

        var text = Heading + "\n" + Description;
        IsEverydayPrice = EverydayPriceText().IsMatch(text) || validTo - validFrom >= EverydayPriceMinimumRun;

        // REMA: "Ved køb af flere end 6 stk. pr. variant pr. dag er prisen 20.53 pr. stk." Above the limit REMA charges
        // its normal shelf price, so that price is the normal price (Tjek sometimes delivers it as pre_price too).
        int? limit = null;
        var bulk = QuantityLimitText().Match(text);
        if (bulk.Success) limit = int.Parse(bulk.Groups["count"].Value, CultureInfo.InvariantCulture);
        var max = MaxPerCustomerText().Match(text);
        MaxPerCustomer = max.Success ? int.Parse(max.Groups[1].Value, CultureInfo.InvariantCulture) : limit;

        var pricing = OfferPricing.Parse(text, price);
        Price = pricing.Price;
        AppPrice = pricing.AppPrice;
        RequiresAppOrMembership = pricing.RequiresApp;

        BuyCount = OfferPricing.BuyCount(text);
        // Tjek's pre-price for a "2 for 15" offer is either one piece's or the bundle's; the bundle's is never below
        // the bundle price, one piece's normally is.
        if (PrePrice is { } pre && BuyCount > 1 && pre >= Price) PrePrice = decimal.Round(pre / BuyCount, 2);
        PrePrice ??= (bulk.Success ? OfferPricing.ParseAmount(bulk.Groups["price"].Value) : null)
                     ?? OfferPricing.NormalPrice(text);
        SetUnitPrice();
    }

    /// <summary>Works out <see cref="UnitPrice"/> from the text and size; call after the price is set.</summary>
    public void SetUnitPrice()
    {
        var unit = Domain.UnitPrice.For(Heading, Description, OfferPricing.PerPiece(AppPrice ?? Price, BuyCount));
        UnitPrice = unit?.Amount;
        UnitPriceUnit = unit?.Unit;
    }

    /// <summary>
    /// Copies a local offer as it stands on <paramref name="today"/>. Its ingredient is fixed, so the row counts as
    /// mapped by hand and the matcher leaves it alone. A running offer is an everyday price, not a campaign.
    /// </summary>
    public void PublishLocal(LocalOffer local, DateOnly today)
    {
        Source = OfferSource.Local;
        TjekId = null;
        LocalOfferId = local.Id;
        StoreId = local.StoreId;
        Heading = local.Heading.Trim();
        Description = string.IsNullOrWhiteSpace(local.Note) ? null : local.Note.Trim();
        Price = local.Price;
        PrePrice = local.PrePrice;
        BuyCount = local.BuyCount;
        AppPrice = null;
        RequiresAppOrMembership = false;
        MaxPerCustomer = null;

        var (first, last) = local.PublishedDays(today);
        ValidFrom = DanishTime.StartOf(first);
        ValidTo = DanishTime.StartOf(last.AddDays(1));
        IsEverydayPrice = local.IsRunning;
        SetUnitPrice();

        ReplaceIngredients([local.IngredientId]);
        IsManuallyMapped = true;
    }

    /// <summary>Replaces automatic matches. Ignored once a person has mapped the offer.</summary>
    /// <returns>True when the set of ingredients changed.</returns>
    public bool SetMatchedIngredients(IReadOnlyCollection<int> ingredientIds)
    {
        if (IsManuallyMapped) return false;
        return ReplaceIngredients(ingredientIds);
    }

    /// <summary>A person's mapping. An empty list means "no ingredient" (e.g. non-food that was matched wrongly).</summary>
    public void MapManually(IReadOnlyCollection<int> ingredientIds)
    {
        ReplaceIngredients(ingredientIds);
        IsManuallyMapped = true;
    }

    /// <summary>Undoes a person's mapping: the matcher's <paramref name="matchedIngredientIds"/> apply again.</summary>
    public void ResetToMatched(IReadOnlyCollection<int> matchedIngredientIds)
    {
        IsManuallyMapped = false;
        ReplaceIngredients(matchedIngredientIds);
    }

    private bool ReplaceIngredients(IReadOnlyCollection<int> ingredientIds)
    {
        var current = Ingredients.Select(i => i.IngredientId).ToHashSet();
        if (current.SetEquals(ingredientIds)) return false;

        Ingredients.RemoveAll(i => !ingredientIds.Contains(i.IngredientId));
        foreach (var id in ingredientIds.Where(id => !current.Contains(id)))
            Ingredients.Add(new OfferIngredient { IngredientId = id });
        return true;
    }

    [GeneratedRegex(@"fast\s+lav\s+pris", RegexOptions.IgnoreCase)]
    private static partial Regex EverydayPriceText();

    // "Maks. 3 poser pr. kunde", "Max 2 stk. pr. kunde", Netto's "Max. 6 stk. pr. variant pr. kunde pr. dag".
    [GeneratedRegex(@"ma(?:ks|x)\.?\s*(\d+)\s*[\p{L}.]*(?:\s*pr\.?\s*variant)?\s*pr\.?\s*kunde", RegexOptions.IgnoreCase)]
    private static partial Regex MaxPerCustomerText();

    // REMA: "Ved køb af flere end 72 stk. pr. variant pr. dag er prisen op til 7.50 pr. stk."
    [GeneratedRegex(@"flere\s+end\s+(?<count>\d+)\s*stk\.?(?:\s*pr\.?\s*variant)?\s*pr\.?\s*dag\s+er\s+prisen\s+(?:op\s+til\s+)?(?<price>\d+(?:[.,]\d{1,2})?)",
        RegexOptions.IgnoreCase)]
    private static partial Regex QuantityLimitText();
}
