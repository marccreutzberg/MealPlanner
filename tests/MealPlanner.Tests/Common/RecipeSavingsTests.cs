using MealPlanner.Api.Common.Meals;
using MealPlanner.Api.Common.Offers;
using MealPlanner.Api.Domain;

namespace MealPlanner.Tests.Common;

public class RecipeSavingsTests
{
    private static readonly DateOnly Today = new(2026, 11, 7);

    private static OfferLookup.CurrentOffer Offer(int id, string heading, decimal price, decimal? prePrice = null) =>
        new(id, 1, "REMA 1000", heading, null, price, prePrice, false, false, Today.AddDays(3), []);

    private static readonly OfferLookup Offers = new(
    [
        Offer(1, "Hakket oksekød 8-12%", 40m, prePrice: 55m),
        Offer(2, "Barilla pasta", 10m),
        Offer(3, "Dansk salt", 4m),
    ]);

    private static RecipeSavings.Line Line(string text, bool isMain = false) => new(text, null, null, isMain);

    [Fact]
    public void Saving_is_the_pre_price_or_the_assumed_share_per_line()
    {
        var estimate = RecipeSavings.For([Line("hakket oksekød", true), Line("pasta"), Line("løg")], Offers, Pantry.Empty);

        // 55 - 40 for the meat, 25 % of 10 for the pasta, nothing for the onion.
        Assert.Equal(17.5m, estimate.Saving);
        Assert.Equal(["hakket oksekød", "pasta"], estimate.Hits.Select(h => h.Text));
    }

    [Fact]
    public void Basics_do_not_count()
    {
        var estimate = RecipeSavings.For([Line("salt"), Line("pasta")], Offers, new Pantry(["Salt"]));

        Assert.Equal(2.5m, estimate.Saving);
        Assert.DoesNotContain(estimate.Hits, h => h.Text == "salt");
    }

    [Fact]
    public void Last_eaten_is_the_latest_past_plan_day_or_basket_day()
    {
        DateOnly[] plan = [Today.AddDays(-20), Today.AddDays(-6), Today.AddDays(2)];

        Assert.Equal(Today.AddDays(-6), Recipe.LastEaten(plan, null, Today));
        Assert.Equal(Today.AddDays(-1), Recipe.LastEaten(plan, Today.AddDays(-1), Today));
        Assert.Equal(Today.AddDays(-6), Recipe.LastEaten(plan, Today.AddDays(-30), Today));
        Assert.Null(Recipe.LastEaten([Today.AddDays(2)], null, Today));
    }
}
