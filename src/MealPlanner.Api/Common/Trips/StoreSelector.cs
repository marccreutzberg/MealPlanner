using System.Text.RegularExpressions;
using MealPlanner.Api.Common.Offers;
using MealPlanner.Api.Domain;

namespace MealPlanner.Api.Common.Trips;

/// <summary>
/// Plans the shopping trip (spec 4, "Butiksplan" and 12.5): the home store is always visited, the stop that saves
/// the most becomes number two, and a third stop only comes along when it saves more than the household's threshold.
/// Stores in the same stop group (Lidl and Coop 365 in Odder) are one stop. Stores an item is flagged to are always
/// visited. Pure; no database.
/// </summary>
/// <remarks>
/// A saving is the normal price minus the price of one piece when the normal price is known (Tjek's pre-price or
/// the text, see <see cref="Domain.Offer.Update"/>), otherwise an assumed share of the price. "2 for 15" is compared
/// as 7,50 a piece; kg prices are not normalised yet.
/// </remarks>
public static partial class StoreSelector
{
    /// <summary>A campaign without a pre-price is assumed to be 20 % below normal: saving = 25 % of the offer price.</summary>
    public const decimal AssumedCampaignSaving = 0.25m;

    /// <summary>An everyday low price (Lidl "Fast lav pris") is assumed to be 10 % below a normal shop.</summary>
    public const decimal AssumedEverydaySaving = 0.10m;

    private const int MaxStops = 3;

    private static readonly HashSet<int> NoOffers = [];

    public sealed record Store(int Id, string Name, bool IsHome, string? StopGroup);

    /// <param name="Price">The price as printed, for <paramref name="BuyCount"/> pieces.</param>
    /// <param name="PrePrice">The normal price of one piece.</param>
    public sealed record Offer(int Id, int StoreId, string Heading, decimal Price, decimal? PrePrice, bool IsEverydayPrice,
        DateOnly LastValidDay, decimal? AppPrice = null, string? AppLabel = null, int BuyCount = 1, string? Description = null)
    {
        /// <summary>How many of this offer's packages the amount takes: "10 stk." æg is one tray of ten.</summary>
        public int Packs(string? quantity) => PackCount.For(quantity, Heading, Description);

        /// <summary>What the household pays for one piece: the app or member price when there is one.</summary>
        public decimal EffectivePrice => OfferPricing.PerPiece(AppPrice ?? Price, BuyCount);
    }

    /// <param name="ChosenOfferId">An offer chosen by hand in the flagged store; it is used as long as it is in <paramref name="Offers"/>.</param>
    /// <param name="NoOffer">"Intet tilbud" chosen by hand: the item goes to the flagged store without an offer.</param>
    public sealed record Item(int Id, string Name, string? Variant, string? Quantity, string? Tag, int? FlaggedStoreId,
        bool IsBought, List<Offer> Offers, string? Category = null, int CategorySort = int.MaxValue,
        int? ChosenOfferId = null, bool NoOffer = false);

    public sealed record PlannedItem(Item Item, Offer? Offer, int Count, decimal? LinePrice);

    public sealed record Visit(Store Store, List<PlannedItem> Items)
    {
        public decimal Subtotal => Items.Sum(i => i.LinePrice ?? 0);
    }

    public sealed record Plan(List<Visit> Visits, decimal EstimatedSaving);

    public static Plan Choose(List<Store> stores, List<Item> items, decimal thirdStopThreshold)
    {
        var home = stores.FirstOrDefault(s => s.IsHome) ?? throw new InvalidOperationException("The household has no home store");
        var stops = stores.GroupBy(StopKey).ToDictionary(g => g.Key, g => g.ToList());
        var homeStop = StopKey(home);

        var chosen = new HashSet<string> { homeStop };
        foreach (var item in items.Where(i => i.FlaggedStoreId is not null))
        {
            var flagged = stores.FirstOrDefault(s => s.Id == item.FlaggedStoreId);
            if (flagged is not null) chosen.Add(StopKey(flagged));
        }

        // Second stop: anything that saves money. Third stop: only when worth the extra drive.
        if (chosen.Count < 2) AddBestStop(chosen, stops, items, minimumGain: 0);
        if (chosen.Count < MaxStops) AddBestStop(chosen, stops, items, minimumGain: thirdStopThreshold);

        return DistributeOver(chosen.SelectMany(k => stops[k]).ToList(), home, items);
    }

    /// <summary>
    /// Spreads the items over stores chosen beforehand (a saved trip): each chosen store brings its stop-group
    /// partners, the home store is always there, and an item flagged to a store that is not chosen goes home.
    /// </summary>
    public static Plan Distribute(List<Store> stores, IReadOnlyCollection<int> chosenStoreIds, List<Item> items)
    {
        var home = stores.FirstOrDefault(s => s.IsHome) ?? throw new InvalidOperationException("The household has no home store");
        var visitable = Visitable(stores, chosenStoreIds);
        return DistributeOver([.. stores.Where(s => visitable.Contains(s.Id))], home, items);
    }

    /// <summary>The store ids a choice covers: the chosen stores, their stop-group partners and the home store.</summary>
    public static HashSet<int> Visitable(List<Store> stores, IReadOnlyCollection<int> chosenStoreIds)
    {
        var chosenStops = stores.Where(s => s.IsHome || chosenStoreIds.Contains(s.Id)).Select(StopKey).ToHashSet();
        return [.. stores.Where(s => chosenStops.Contains(StopKey(s))).Select(s => s.Id)];
    }

    private static Plan DistributeOver(List<Store> visitable, Store home, List<Item> items)
    {
        var assigned = items.Select(item => (Item: item, Placed: Assign(item, visitable, home, NoOffers), Shared: false)).ToList();

        // "Ost" next to "Havarti (Castello)" on the same offer: the generic item takes another offer when there is one;
        // otherwise both point at the same offer, which is most likely one purchase, so its saving counts once.
        var specificOffers = assigned
            .Where(a => IsSpecific(a.Item) && a.Placed.Offer is not null)
            .Select(a => a.Placed.Offer!.Id)
            .ToHashSet();
        for (var i = 0; i < assigned.Count; i++)
        {
            var (item, placed, _) = assigned[i];
            if (IsSpecific(item) || placed.Offer is not { } offer || !specificOffers.Contains(offer.Id)) continue;
            var other = Assign(item, visitable, home, specificOffers);
            assigned[i] = other.Offer is not null ? (item, other, false) : (item, placed, true);
        }

        var byStore = visitable.ToDictionary(s => s.Id, _ => new List<PlannedItem>());
        decimal saving = 0;
        foreach (var (item, (store, offer), shared) in assigned)
        {
            var count = offer?.Packs(item.Quantity) ?? PieceCount(item.Quantity);
            byStore[store.Id].Add(new PlannedItem(item, offer, count, offer?.EffectivePrice * count));
            if (offer is not null && !shared) saving += Saving(offer) * count;
        }

        var visits = visitable
            .Select(s => new Visit(s, byStore[s.Id]))
            .Where(v => v.Items.Count > 0 || v.Store.IsHome) // the home store is always on the plan (spec 4)
            .OrderByDescending(v => v.Store.IsHome)       // the home store first ("REMA først"), then the bigger baskets
            .ThenByDescending(v => v.Subtotal)
            .ToList();
        return new Plan(visits, decimal.Round(saving, 2));
    }

    /// <summary>An item with a variant or brand ("Havarti, Castello") as opposed to a plain "Ost".</summary>
    private static bool IsSpecific(Item item) => !string.IsNullOrWhiteSpace(item.Variant);

    private static void AddBestStop(HashSet<string> chosen, Dictionary<string, List<Store>> stops, List<Item> items, decimal minimumGain)
    {
        var current = Evaluate(chosen, stops, items);
        var best = stops.Keys
            .Where(k => !chosen.Contains(k))
            .Select(k => (Key: k, Gain: Evaluate([.. chosen, k], stops, items) - current))
            .OrderByDescending(x => x.Gain)
            .FirstOrDefault();
        if (best.Key is not null && best.Gain > minimumGain) chosen.Add(best.Key);
    }

    /// <summary>Total estimated saving when shopping in these stops.</summary>
    private static decimal Evaluate(IEnumerable<string> stopKeys, Dictionary<string, List<Store>> stops, List<Item> items)
    {
        var storeIds = stopKeys.SelectMany(k => stops[k]).Select(s => s.Id).ToHashSet();
        return items
            .Where(i => i.FlaggedStoreId is null)
            .Select(i => (Item: i, Offer: i.Offers.Where(o => storeIds.Contains(o.StoreId)).MinBy(o => o.EffectivePrice)))
            .Where(x => x.Offer is not null)
            .Sum(x => Saving(x.Offer!) * x.Offer!.Packs(x.Item.Quantity));
    }

    /// <param name="skipOffers">Offers the item must not take (already used by a more specific item).</param>
    private static (Store Store, Offer? Offer) Assign(Item item, List<Store> visitable, Store home, IReadOnlySet<int> skipOffers)
    {
        if (item.FlaggedStoreId is { } flagged)
        {
            // Choose always visits flagged stores; on a saved trip without that store the item goes home.
            var flaggedStore = visitable.FirstOrDefault(s => s.Id == flagged);
            if (flaggedStore is null) return (home, null);
            if (item.NoOffer) return (flaggedStore, null);
            // A choice made by hand wins over price and over the generic/specific sharing rule.
            if (item.ChosenOfferId is { } chosenId && item.Offers.FirstOrDefault(o => o.Id == chosenId) is { } chosen)
                return (flaggedStore, chosen);
            return (flaggedStore, item.Offers.Where(o => o.StoreId == flagged && !skipOffers.Contains(o.Id)).MinBy(o => o.EffectivePrice));
        }

        var ids = visitable.Select(s => s.Id).ToHashSet();
        var cheapest = item.Offers
            .Where(o => ids.Contains(o.StoreId) && !skipOffers.Contains(o.Id))
            .OrderBy(o => o.EffectivePrice)
            .ThenBy(o => o.StoreId == home.Id ? 0 : 1)
            .FirstOrDefault();
        return cheapest is null ? (home, null) : (visitable.First(s => s.Id == cheapest.StoreId), cheapest);
    }

    /// <summary>
    /// Pre-price minus what is paid when Tjek has a pre-price; else the price without the app minus the app price;
    /// else an assumed share of the price.
    /// </summary>
    public static decimal Saving(Offer offer)
    {
        var paid = offer.EffectivePrice;
        // A known normal price settles it: a discount under 10 % ("Ta' 2 for 15", 7,95 each) is worth no detour.
        if (OfferPricing.DiscountShare(paid, offer.PrePrice) is { } share)
            return share >= OfferPricing.SmallDiscountShare ? offer.PrePrice!.Value - paid : 0;
        if (offer.AppPrice is { } app && app < offer.Price) return OfferPricing.PerPiece(offer.Price - app, offer.BuyCount);
        return paid * (offer.IsEverydayPrice ? AssumedEverydaySaving : AssumedCampaignSaving);
    }

    /// <summary>"5 stk." -> 5, "2 bakker" -> 2, "3" -> 3. Weights and volumes ("1 kg", "500 g") count as one package.</summary>
    public static int PieceCount(string? quantity)
    {
        if (string.IsNullOrWhiteSpace(quantity)) return 1;
        var match = Pieces().Match(quantity.Trim());
        return match.Success && int.TryParse(match.Groups[1].Value, out var n) && n is > 0 and < 100 ? n : 1;
    }

    private static string StopKey(Store store) => store.StopGroup ?? "store-" + store.Id;

    [GeneratedRegex(@"^(\d+)\s*(stk\.?|bakker?|pk\.?|pakker?|poser?|flasker?|dåser?|ruller?|glas)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Pieces();
}
