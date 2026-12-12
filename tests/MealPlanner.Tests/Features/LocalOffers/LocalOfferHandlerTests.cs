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

    [Fact]
    public async Task New_price_inherits_permanent_from_the_offer_it_replaces_in_that_store()
    {
        var first = await AddAsync(new AddLocalOffer.Command(["rema", "løvbjerg"], "Mælk", 7.99m));
        await UpdateAsync(new UpdateLocalOffer.Command(first.Added.Single(o => o.Store == "REMA 1000").Id, IsPermanent: true));

        var second = await AddAsync(new AddLocalOffer.Command(["rema", "løvbjerg"], "Mælk", 6.95m));

        Assert.True(second.Added.Single(o => o.Store == "REMA 1000").IsPermanent);
        Assert.False(second.Added.Single(o => o.Store == "Løvbjerg").IsPermanent);
    }

    [Fact]
    public async Task Explicit_isPermanent_false_overrides_the_replaced_offer()
    {
        var first = await AddAsync(new AddLocalOffer.Command(["rema"], "Mælk", 7.99m, IsPermanent: true));
        Assert.True(first.Added.Single().IsPermanent);

        var second = await AddAsync(new AddLocalOffer.Command(["rema"], "Mælk", 6.95m, IsPermanent: false));

        Assert.False(second.Added.Single().IsPermanent);
    }

    [Fact]
    public async Task Update_sets_permanent_and_note_without_ending_or_confirming()
    {
        var added = (await AddAsync(new AddLocalOffer.Command(["rema"], "Mælk", 7.99m))).Added.Single();
        clock.Now = clock.Now.AddDays(40);

        var updated = await UpdateAsync(new UpdateLocalOffer.Command(added.Id, IsPermanent: true, Note: " Altid 7,99 "));

        Assert.True(updated.IsPermanent);
        Assert.Equal("Altid 7,99", updated.Note);
        Assert.False(updated.IsStale);
        Assert.False(updated.IsEnded);
        Assert.Equal(added.LastConfirmedUtc, updated.LastConfirmedUtc);
    }

    [Fact]
    public async Task Update_leaves_fields_it_is_not_given()
    {
        var added = (await AddAsync(new AddLocalOffer.Command(["rema"], "Mælk", 7.99m, Note: "Gammel"))).Added.Single();
        await UpdateAsync(new UpdateLocalOffer.Command(added.Id, IsPermanent: true));

        var updated = await UpdateAsync(new UpdateLocalOffer.Command(added.Id, Note: "Ny"));

        Assert.True(updated.IsPermanent);
        Assert.Equal("Ny", updated.Note);
    }

    [Fact]
    public async Task Update_of_an_ended_offer_is_invalid()
    {
        var id = (await AddAsync(new AddLocalOffer.Command(["rema"], "Mælk", 7.99m))).Added.Single().Id;
        await new EndLocalOffer.Handler(testDb.NewContext(), jobs, clock).HandleAsync(id, Ct);

        var result = await new UpdateLocalOffer.Handler(testDb.NewContext(), clock)
            .HandleAsync(new UpdateLocalOffer.Command(id, IsPermanent: true), Ct);

        Assert.False(result.IsSuccess);
        Assert.Contains("ended", result.Error!.Message);
    }

    [Fact]
    public async Task Update_of_an_unknown_offer_is_not_found()
    {
        var result = await new UpdateLocalOffer.Handler(testDb.NewContext(), clock)
            .HandleAsync(new UpdateLocalOffer.Command(999, IsPermanent: true), Ct);

        Assert.False(result.IsSuccess);
        Assert.Contains("999", result.Error!.Message);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<LocalOfferDto> UpdateAsync(UpdateLocalOffer.Command command)
    {
        using var db = testDb.NewContext();
        var result = await new UpdateLocalOffer.Handler(db, clock).HandleAsync(command, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<AddLocalOffer.Response> AddAsync(AddLocalOffer.Command command)
    {
        using var db = testDb.NewContext();
        var result = await new AddLocalOffer.Handler(db, jobs, clock).HandleAsync(command, householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }
}
