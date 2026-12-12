using MealPlanner.Api.Domain;

namespace MealPlanner.Tests.Domain;

public class LocalOfferTests
{
    private static readonly DateOnly Today = new(2026, 11, 14);

    private static LocalOffer Milk(DateOnly? validTo = null, DateOnly? validFrom = null) => new()
    {
        Id = 7, StoreId = 1, Heading = "Mælk", IngredientId = 3, Price = 7.99m,
        ValidFrom = validFrom ?? Today.AddDays(-10), ValidTo = validTo,
        LastConfirmedUtc = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public void Permanent_offer_is_never_stale()
    {
        var offer = Milk();
        offer.IsPermanent = true;

        Assert.False(offer.IsStale(offer.LastConfirmedUtc.AddDays(400)));
    }

    [Fact]
    public void Running_offer_covers_the_next_seven_days()
    {
        Assert.Equal((Today, Today.AddDays(6)), Milk().PublishedDays(Today));
    }

    [Fact]
    public void Running_offer_that_starts_later_covers_seven_days_from_its_start()
    {
        var start = Today.AddDays(3);

        Assert.Equal((start, start.AddDays(6)), Milk(validFrom: start).PublishedDays(Today));
    }

    [Fact]
    public void Dated_offer_keeps_its_own_days()
    {
        var offer = Milk(validTo: Today.AddDays(2), validFrom: Today.AddDays(-1));

        Assert.Equal((Today.AddDays(-1), Today.AddDays(2)), offer.PublishedDays(Today));
    }

    [Fact]
    public void Offer_is_active_until_ended_or_past_its_last_day()
    {
        Assert.True(Milk().IsActiveOn(Today));
        Assert.True(Milk(validTo: Today).IsActiveOn(Today));
        Assert.False(Milk(validTo: Today.AddDays(-1)).IsActiveOn(Today));

        var ended = Milk();
        ended.End(DateTimeOffset.UtcNow);
        Assert.False(ended.IsActiveOn(Today));
    }

    [Fact]
    public void Offer_is_stale_when_not_confirmed_for_30_days()
    {
        var offer = Milk();

        Assert.False(offer.IsStale(offer.LastConfirmedUtc.AddDays(30)));
        Assert.True(offer.IsStale(offer.LastConfirmedUtc.AddDays(31)));

        offer.Confirm(offer.LastConfirmedUtc.AddDays(31));
        Assert.False(offer.IsStale(offer.LastConfirmedUtc));
    }

    [Fact]
    public void Ending_twice_keeps_the_first_end()
    {
        var offer = Milk();
        var first = new DateTimeOffset(2026, 11, 14, 8, 0, 0, TimeSpan.Zero);

        Assert.True(offer.End(first));
        Assert.False(offer.End(first.AddHours(1)));
        Assert.Equal(first, offer.EndedUtc);
    }

    [Fact]
    public void Published_running_offer_is_an_everyday_price_with_its_fixed_ingredient()
    {
        var row = new Offer();

        row.PublishLocal(Milk(), Today);

        Assert.Equal(OfferSource.Local, row.Source);
        Assert.Null(row.TjekId);
        Assert.Equal(7, row.LocalOfferId);
        Assert.Equal((Today, Today.AddDays(6)), (row.FirstValidDay, row.LastValidDay));
        Assert.True(row.IsEverydayPrice);
        Assert.True(row.IsManuallyMapped);
        Assert.Equal([3], row.Ingredients.Select(i => i.IngredientId));
        Assert.Equal(7.99m, row.Price);
    }

    [Fact]
    public void Published_dated_offer_is_a_campaign()
    {
        var row = new Offer();

        row.PublishLocal(Milk(validTo: Today.AddDays(3)), Today);

        Assert.False(row.IsEverydayPrice);
        Assert.Equal(Today.AddDays(3), row.LastValidDay);
    }
}
