using MealPlanner.Api.Common.Offers;
using MealPlanner.Api.Common.Stores;

namespace MealPlanner.Api.Common.Meals;

/// <summary>
/// What a dish saves on the offers in a period, in kroner: per ingredient line its best offer (the same matching as the
/// shopping list) and that offer's saving as the trip planner counts it. Basics ("har vi altid") are left out; they are
/// not bought for the dish. Each line counts once, whatever the amount. Pure; no database.
/// </summary>
public static class RecipeSavings
{
    public sealed record Line(string Text, int? IngredientId, string? Ingredient, bool IsMain);

    public sealed record Hit(string Text, bool IsMain, int OfferId, string Store, string Heading, decimal Price,
        string? AppLabel, decimal Saving, DateOnly LastValidDay);

    public sealed record Estimate(decimal Saving, List<Hit> Hits)
    {
        public static Estimate None { get; } = new(0, []);
    }

    public static Estimate For(IEnumerable<Line> lines, OfferLookup offers, Pantry pantry)
    {
        var hits = new List<Hit>();
        foreach (var line in lines)
        {
            if (pantry.Match(line.Text, line.Ingredient) is not null) continue;
            var best = offers.ForItem(line.IngredientId, line.Text, null).FirstOrDefault();
            if (best is null) continue;
            hits.Add(new Hit(line.Text, line.IsMain, best.Id, best.StoreName, best.Heading, best.EffectivePrice, best.AppLabel,
                decimal.Round(StoreSelector.Saving(ToPlannerOffer(best)), 2), best.LastValidDay));
        }
        return new Estimate(hits.Sum(h => h.Saving),
            [.. hits.OrderByDescending(h => h.IsMain).ThenByDescending(h => h.Saving)]);
    }

    private static StoreSelector.Offer ToPlannerOffer(OfferLookup.CurrentOffer o) =>
        new(o.Id, o.StoreId, o.Heading, o.Price, o.PrePrice, o.IsEverydayPrice, o.LastValidDay, o.AppPrice, o.AppLabel);
}
