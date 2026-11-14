using MealPlanner.Api.Features.LocalOffers;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Tests.Features.LocalOffers;

/// <summary>Adding, listing, confirming and ending local offers.</summary>
public class LocalOfferHandlerTests : IDisposable
{
    private readonly TestDb testDb = new();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 11, 14, 10, 0, 0, TimeSpan.Zero));
    private readonly TestJobClient jobs = new();
    private readonly int householdId;

    public LocalOfferHandlerTests()
    {
        householdId = testDb.SeedHousehold("REMA 1000", "Løvbjerg", "Kvickly", "Netto").HouseholdId;
        testDb.SeedIngredient("Mælk");
    }

    public void Dispose() => testDb.Dispose();

    [Fact]
    public async Task Adds_one_running_offer_per_store_and_queues_publishing()
    {
        var response = await AddAsync(new AddLocalOffer.Command(["rema", "løvbjerg", "kvickly"], "mælk", 7.99m));

        Assert.Equal(["Kvickly", "Løvbjerg", "REMA 1000"], response.Added.Select(o => o.Store).Order());
        Assert.All(response.Added, o =>
        {
            Assert.Equal(("Mælk", "Mælk", 7.99m), (o.Heading, o.Ingredient, o.Price));
            Assert.True(o.IsRunning);
            Assert.Equal(new DateOnly(2026, 11, 14), o.ValidFrom);
        });
        Assert.Empty(response.Ended);
        Assert.Equal(1, jobs.Queued<MaterializeLocalOffersJob>());
    }

    [Fact]
    public async Task New_offer_on_the_same_ingredient_ends_the_old_one_in_that_store_only()
    {
        var first = await AddAsync(new AddLocalOffer.Command(["rema", "løvbjerg"], "Mælk", 7.99m));

        var second = await AddAsync(new AddLocalOffer.Command(["rema"], "Mælk", 6.95m, ValidTo: new DateOnly(2026, 11, 20)));

        var ended = Assert.Single(second.Ended);
        Assert.Equal(first.Added.Single(o => o.Store == "REMA 1000").Id, ended.Id);
        Assert.True(ended.IsEnded);

        using var db = testDb.NewContext();
        var active = await db.LocalOffers.Where(l => l.EndedUtc == null).Select(l => l.Price).OrderBy(p => p).ToListAsync(Ct);
        Assert.Equal([6.95m, 7.99m], active);
    }

    [Fact]
    public async Task Unknown_ingredient_suggests_close_names()
    {
        var result = await new AddLocalOffer.Handler(testDb.NewContext(), jobs, clock)
            .HandleAsync(new AddLocalOffer.Command(["rema"], "Mælkk", 7.99m), householdId, Ct);

        Assert.False(result.IsSuccess);
        Assert.Contains("Mælk", result.Error!.Message);
        Assert.Equal(0, jobs.Queued<MaterializeLocalOffersJob>());
    }

    [Fact]
    public async Task Unknown_store_is_an_error()
    {
        var result = await new AddLocalOffer.Handler(testDb.NewContext(), jobs, clock)
            .HandleAsync(new AddLocalOffer.Command(["føtex"], "Mælk", 7.99m), householdId, Ct);

        Assert.Contains("Unknown store", result.Error!.Message);
    }

    [Fact]
    public async Task List_marks_offers_not_confirmed_for_30_days_as_stale_and_confirm_clears_it()
    {
        var added = await AddAsync(new AddLocalOffer.Command(["rema", "netto"], "Mælk", 7.99m));
        clock.Now = clock.Now.AddDays(31);
        await new ConfirmLocalOffer.Handler(testDb.NewContext(), clock)
            .HandleAsync(added.Added.Single(o => o.Store == "Netto").Id, Ct);

        var list = (await new ListLocalOffers.Handler(testDb.NewContext(), clock)
            .HandleAsync(new ListLocalOffers.Query(), householdId, Ct)).Value!;

        Assert.Equal(1, list.Stale);
        Assert.Equal(("REMA 1000", true, 31), (list.Offers[0].Store, list.Offers[0].IsStale, list.Offers[0].DaysSinceConfirmed));
        Assert.False(list.Offers[1].IsStale);
    }

    [Fact]
    public async Task Ended_offer_leaves_the_list_and_queues_publishing()
    {
        var added = await AddAsync(new AddLocalOffer.Command(["rema"], "Mælk", 7.99m));
        var id = added.Added[0].Id;

        var ended = await new EndLocalOffer.Handler(testDb.NewContext(), jobs, clock).HandleAsync(id, Ct);
        var again = await new EndLocalOffer.Handler(testDb.NewContext(), jobs, clock).HandleAsync(id, Ct);

        Assert.True(ended.Value!.IsEnded);
        Assert.True(again.IsSuccess);
        Assert.Equal(2, jobs.Queued<MaterializeLocalOffersJob>()); // add + first end; ending again changes nothing

        var list = (await new ListLocalOffers.Handler(testDb.NewContext(), clock)
            .HandleAsync(new ListLocalOffers.Query(), householdId, Ct)).Value!;
        Assert.Empty(list.Offers);
        var all = (await new ListLocalOffers.Handler(testDb.NewContext(), clock)
            .HandleAsync(new ListLocalOffers.Query(IncludeEnded: true), householdId, Ct)).Value!;
        Assert.Single(all.Offers);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<AddLocalOffer.Response> AddAsync(AddLocalOffer.Command command)
    {
        using var db = testDb.NewContext();
        var result = await new AddLocalOffer.Handler(db, jobs, clock).HandleAsync(command, householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }
}
