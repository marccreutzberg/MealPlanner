using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.LocalOffers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MealPlanner.Tests.Features.LocalOffers;

/// <summary>Local offers become ordinary offer rows: rolled forward while running, gone when ended.</summary>
public class MaterializeLocalOffersJobTests : IDisposable
{
    private static readonly DateOnly Saturday = new(2026, 11, 14);

    private readonly TestDb testDb = new();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 11, 14, 10, 0, 0, TimeSpan.Zero));
    private readonly int remaId;
    private readonly int milkId;

    public MaterializeLocalOffersJobTests()
    {
        remaId = testDb.SeedHousehold("REMA 1000").Stores["REMA 1000"];
        milkId = testDb.SeedIngredient("Mælk");
    }

    public void Dispose() => testDb.Dispose();

    [Fact]
    public async Task Running_offer_is_rolled_forward_in_the_same_row()
    {
        var localId = AddMilk(validTo: null);

        await RunAsync();
        var first = SingleLocalRow();
        Assert.Equal((Saturday, Saturday.AddDays(6)), (first.FirstValidDay, first.LastValidDay));
        Assert.True(first.IsEverydayPrice);
        Assert.Equal(localId, first.LocalOfferId);
        Assert.Equal([milkId], first.Ingredients.Select(i => i.IngredientId));

        clock.Now = clock.Now.AddDays(3);
        await RunAsync();
        var later = SingleLocalRow();
        // Same id: shopping list items and trips that point at the offer keep it.
        Assert.Equal(first.Id, later.Id);
        Assert.Equal((Saturday.AddDays(3), Saturday.AddDays(9)), (later.FirstValidDay, later.LastValidDay));
    }

    [Fact]
    public async Task Ended_offer_disappears_but_is_kept_as_local_offer()
    {
        var localId = AddMilk(validTo: null);
        await RunAsync();

        using (var db = testDb.NewContext())
        {
            (await db.LocalOffers.SingleAsync(l => l.Id == localId, Ct)).End(clock.GetUtcNow());
            await db.SaveChangesAsync(Ct);
        }
        var result = await RunAsync();

        Assert.Equal(new MaterializeLocalOffersJob.Result(0, 1), result);
        using var check = testDb.NewContext();
        Assert.False(await check.Offers.AnyAsync(Ct));
        Assert.True(await check.LocalOffers.AnyAsync(l => l.Id == localId, Ct));
    }

    [Fact]
    public async Task Dated_offer_disappears_after_its_last_day()
    {
        AddMilk(validTo: Saturday.AddDays(1));
        await RunAsync();
        Assert.Equal(Saturday.AddDays(1), SingleLocalRow().LastValidDay);
        Assert.False(SingleLocalRow().IsEverydayPrice);

        clock.Now = clock.Now.AddDays(2);
        await RunAsync();

        using var db = testDb.NewContext();
        Assert.False(await db.Offers.AnyAsync(Ct));
    }

    [Fact]
    public async Task Tjek_offers_are_not_touched()
    {
        using (var db = testDb.NewContext())
        {
            db.Offers.Add(new Offer
            {
                TjekId = "tjek-1", StoreId = remaId, Heading = "Arla minimælk", Price = 9.95m,
                ValidFrom = clock.Now.AddDays(-40), ValidTo = clock.Now.AddDays(-35),
            });
            await db.SaveChangesAsync(Ct);
        }

        await RunAsync();

        using var check = testDb.NewContext();
        var tjek = await check.Offers.SingleAsync(Ct);
        Assert.Equal(("tjek-1", OfferSource.Tjek), (tjek.TjekId, tjek.Source));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private int AddMilk(DateOnly? validTo)
    {
        using var db = testDb.NewContext();
        var offer = new LocalOffer
        {
            StoreId = remaId, Heading = "Mælk", IngredientId = milkId, Price = 7.99m, ValidFrom = Saturday.AddDays(-5),
            ValidTo = validTo, CreatedUtc = clock.Now, LastConfirmedUtc = clock.Now,
        };
        db.LocalOffers.Add(offer);
        db.SaveChanges();
        return offer.Id;
    }

    private async Task<MaterializeLocalOffersJob.Result> RunAsync()
    {
        using var db = testDb.NewContext();
        return await new MaterializeLocalOffersJob(db, clock, NullLogger<MaterializeLocalOffersJob>.Instance).RunAsync(Ct);
    }

    private Offer SingleLocalRow()
    {
        using var db = testDb.NewContext();
        return db.Offers.Include(o => o.Ingredients).Single(o => o.Source == OfferSource.Local);
    }
}
