using System.Globalization;
using System.Text.RegularExpressions;

namespace MealPlanner.Api.Domain;

/// <summary>An offer fetched from Tjek. Shared reference data, identified by the Tjek offer id.</summary>
public partial class Offer
{
    // Lidl's "Fast lav pris" runs for months; Kvickly's Christmas menus run ~12 weeks and are still campaigns.
    private static readonly TimeSpan EverydayPriceMinimumRun = TimeSpan.FromDays(120);

    public int Id { get; set; }
    public string TjekId { get; set; } = "";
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
