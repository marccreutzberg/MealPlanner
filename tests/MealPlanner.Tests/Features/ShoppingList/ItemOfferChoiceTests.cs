using System.Net;
using System.Text;
using MealPlanner.Api.Common.Lists;
using MealPlanner.Api.Common.Offers;
using MealPlanner.Api.Common.Tjek;
using MealPlanner.Api.Common.Trips;
using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.Offers;
using MealPlanner.Api.Features.ShoppingList;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MealPlanner.Tests.Features.ShoppingList;

/// <summary>
/// "Skyr": the app picks Løvbjerg's small cup (cheapest piece); the household wants the 1 kg tub. The alternatives come
/// cheapest per kilo first, a choice by hand holds through the daily fetch and goes when its offer runs out.
/// </summary>
public class ItemOfferChoiceTests : IDisposable
{
    private readonly TestDb testDb = new();
    // Sunday 15/11 2026.
    private readonly TestClock clock = new(new DateTimeOffset(2026, 11, 15, 10, 0, 0, TimeSpan.Zero));
    private readonly int householdId;
    private readonly Dictionary<string, int> stores;
    private readonly int itemId;
    private readonly int cupId, lidlId, coopId;

    public ItemOfferChoiceTests()
    {
        (householdId, stores) = testDb.SeedHousehold("REMA 1000", "Løvbjerg", "Lidl", "Coop 365");
        testDb.SeedIngredient("Mælk"); // the list needs a category to show items under
        using var db = testDb.NewContext();
        var cup = Offer("tjek-cup", "Løvbjerg", "Dr. Oetker dessert, Milka el. Oreo snack, Rice'n'go el. Skyr",
            "Flere varianter", 6.99m, lastDay: 19);
        var lidl = Offer("tjek-lidl", "Lidl", "MADVÆRKET Skyr naturel", "1000 g / stk. Pr. kg 19,95", 19.95m, lastDay: 30);
        lidl.CatalogLink = "https://etilbudsavis.dk/Lidl?publication=abc&offer=tjek-lidl";
        var coop = Offer("tjek-coop", "Coop 365", "Cheasy skyr", "1 kg. Kg-pris 20,00. 1 stk.", 20m, lastDay: 18);
        db.Offers.AddRange(cup, lidl, coop);
        var list = new MealPlanner.Api.Domain.ShoppingList { HouseholdId = householdId, Name = "Indkøbsliste" };
        var item = new ShoppingListItem { ShoppingList = list, Name = "Skyr", AddedAt = clock.Now };
        db.ShoppingListItems.Add(item);
        db.SaveChanges();
        (itemId, cupId, lidlId, coopId) = (item.Id, cup.Id, lidl.Id, coop.Id);
    }

    public void Dispose() => testDb.Dispose();

    [Fact]
    public async Task Alternatives_come_cheapest_per_kilo_first_and_those_without_last()
    {
        var offers = await GetOffersAsync();

        Assert.Equal(["Lidl", "Coop 365", "Løvbjerg"], offers.Offers.Select(o => o.Store));
        Assert.Equal([19.95m, 20.00m, null], offers.Offers.Select(o => o.UnitPrice));
        Assert.Equal(["1000 g", "1 kg", null], offers.Offers.Select(o => o.Size));
        // Nothing chosen yet: the app takes the cheapest piece.
        Assert.Equal(GetItemOffers.ChoiceKind.Automatic, offers.Choice);
        Assert.Equal(cupId, offers.Offers.Single(o => o.IsCurrent).OfferId);
    }

    [Fact]
    public async Task Chosen_offer_moves_the_item_to_its_store_on_the_trip()
    {
        var trip = await new TripService(testDb.NewContext(), clock).CreateAsync(householdId, null, [stores["Løvbjerg"]], Ct);
        Assert.Equal(stores["Løvbjerg"], trip.Items.Single().StoreId);

        await ChooseAsync(item => item.SelectOffer(lidlId, stores["Lidl"]));

        using var db = testDb.NewContext();
        var after = await db.ShoppingTrips.Include(t => t.Items).Include(t => t.Stores).SingleAsync(Ct);
        var line = after.Items.Single();
        Assert.Equal((stores["Lidl"], lidlId, 19.95m), (line.StoreId, line.OfferId, line.UnitPrice));
        Assert.Equal("MADVÆRKET Skyr naturel", line.OfferHeading);
        // Løvbjerg has nothing left to buy and leaves the trip; the home store always stays.
        Assert.Equal([stores["REMA 1000"], stores["Lidl"]], after.Stores.Select(s => s.StoreId).Order());
    }

    [Fact]
    public async Task Chosen_offer_survives_the_daily_fetch_and_rematch()
    {
        await ChooseAsync(item => item.SelectOffer(lidlId, stores["Lidl"]));

        await RunFetchAsync();

        var offers = await GetOffersAsync();
        Assert.Equal(GetItemOffers.ChoiceKind.Offer, offers.Choice);
        Assert.Equal(lidlId, offers.Offers.Single(o => o.IsCurrent).OfferId);
        Assert.Equal(stores["Lidl"], offers.StoreId);
    }

    [Fact]
    public async Task Item_goes_back_to_the_automatic_choice_when_the_chosen_offer_runs_out()
    {
        await ChooseAsync(item => item.SelectOffer(coopId, stores["Coop 365"]));

        clock.Now = clock.Now.AddDays(4); // Thursday 19/11: Coop's offer ended Wednesday
        // Shown as automatic at once, before the clean-up has run.
        var before = await GetOffersAsync();
        Assert.Equal(GetItemOffers.ChoiceKind.Automatic, before.Choice);
        Assert.Equal(cupId, before.Offers.Single(o => o.IsCurrent).OfferId);

        await RunFetchAsync();

        using var db = testDb.NewContext();
        var item = await db.ShoppingListItems.SingleAsync(i => i.Id == itemId, Ct);
        Assert.Equal((null, null, (StoreFlagSource?)null), (item.OfferId, item.FlaggedStoreId, item.FlagSource));
    }

    [Fact]
    public async Task No_offer_keeps_the_store_and_marks_no_offer()
    {
        await ChooseAsync(item => item.SelectNoOffer(stores["Lidl"]));

        var offers = await GetOffersAsync();

        Assert.Equal((GetItemOffers.ChoiceKind.NoOffer, (int?)stores["Lidl"]), (offers.Choice, offers.StoreId));
        Assert.DoesNotContain(offers.Offers, o => o.IsCurrent);
        using var db = testDb.NewContext();
        var list = await ShoppingListViews.LoadAsync(db, householdId, clock, Ct);
        Assert.Null(list.Categories.SelectMany(c => c.Items).Single().BestOffer);
    }

    [Fact]
    public async Task Each_offer_links_to_its_catalogue_when_the_feed_named_one()
    {
        var offers = await GetOffersAsync();

        Assert.Equal(["https://etilbudsavis.dk/Lidl?publication=abc&offer=tjek-lidl", null, null],
            offers.Offers.Select(o => o.CatalogLink));
    }

    [Fact]
    public async Task Offers_of_other_variants_come_after_those_of_the_items_variant()
    {
        Assert.Empty((await GetOffersAsync()).OtherOffers);

        await ChooseAsync(item => item.Variant = "Cheasy");
        var offers = await GetOffersAsync();

        Assert.Equal(["Coop 365"], offers.Offers.Select(o => o.Store));
        Assert.Equal(["Lidl", "Løvbjerg"], offers.OtherOffers.Select(o => o.Store));
    }

    [Fact]
    public async Task List_tells_when_only_other_variants_are_on_offer()
    {
        await ChooseAsync(item => item.Variant = "Arla");

        using var db = testDb.NewContext();
        var listItem = (await ShoppingListViews.LoadAsync(db, householdId, clock, Ct)).Categories.SelectMany(c => c.Items).Single();

        Assert.Equal((0, true), (listItem.OfferCount, listItem.HasOtherVariants));
    }

    [Fact]
    public async Task Choosing_an_offer_and_remembering_makes_its_brand_the_variant()
    {
        await RememberBrandAsync(lidlId);

        var offers = await GetOffersAsync();
        Assert.Equal("Madværket", offers.Variant);
        Assert.Equal(["Lidl"], offers.Offers.Select(o => o.Store));
        Assert.Equal(["Coop 365", "Løvbjerg"], offers.OtherOffers.Select(o => o.Store));
        using var db = testDb.NewContext();
        var preference = await db.ItemVariantPreferences.SingleAsync(Ct);
        Assert.Equal(("skyr", "Madværket"), (preference.ItemName, preference.Variant));
    }

    [Fact]
    public async Task An_offer_without_a_brand_leaves_the_variant_alone()
    {
        await ChooseAsync(item => item.Variant = "Cheasy");

        await RememberBrandAsync(cupId); // "Dr. Oetker dessert, …": no brand to remember

        Assert.Equal("Cheasy", (await GetOffersAsync()).Variant);
        using var db = testDb.NewContext();
        Assert.Empty(await db.ItemVariantPreferences.ToListAsync(Ct));
    }

    [Fact]
    public async Task An_offer_that_fits_the_variant_keeps_the_variant_written_by_hand()
    {
        await ChooseAsync(item => item.Variant = "naturel");

        await RememberBrandAsync(lidlId); // "MADVÆRKET Skyr naturel" fits "naturel": it stays

        Assert.Equal("naturel", (await GetOffersAsync()).Variant);
        using var db = testDb.NewContext();
        Assert.Equal("naturel", (await db.ItemVariantPreferences.SingleAsync(Ct)).Variant);
    }

    private async Task RememberBrandAsync(int offerId)
    {
        using var db = testDb.NewContext();
        var item = await db.ShoppingListItems.SingleAsync(i => i.Id == itemId, Ct);
        var offers = await OfferLookup.LoadAsync(db, householdId, DanishTime.Today(clock), Ct);
        await ChooseItemOffer.RememberBrandAsync(db, householdId, item, offers.Find(offerId)!, offers, Ct);
        await db.SaveChangesAsync(Ct);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Offer Offer(string tjekId, string store, string heading, string description, decimal price, int lastDay)
    {
        var offer = new Offer { TjekId = tjekId, StoreId = stores[store] };
        offer.Update(heading, description, price, null, new DateTimeOffset(2026, 11, 11, 23, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, lastDay, 23, 0, 0, TimeSpan.Zero));
        return offer;
    }

    private async Task<GetItemOffers.Response> GetOffersAsync()
    {
        var result = await new GetItemOffers.Handler(testDb.NewContext(), clock).HandleAsync(itemId, householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    /// <summary>What ChooseItemOffer does, without the realtime notification.</summary>
    private async Task ChooseAsync(Action<ShoppingListItem> choose)
    {
        using var db = testDb.NewContext();
        var item = await db.ShoppingListItems.SingleAsync(i => i.Id == itemId, Ct);
        choose(item);
        await db.SaveChangesAsync(Ct);
        await new TripService(db, clock).FollowOfferChoiceAsync(householdId, item, Ct);
    }

    private async Task RunFetchAsync()
    {
        using var db = testDb.NewContext();
        var tjek = new TjekClient(new HttpClient(new OneOfferPerChain()) { BaseAddress = new Uri(TjekClient.BaseAddress) });
        await new FetchOffersJob(db, tjek, new TestJobClient(), clock, NullLogger<FetchOffersJob>.Instance).RunAsync(Ct);
    }

    /// <summary>Tjek answers every chain with one unrelated offer, so no chain counts as failed.</summary>
    private sealed class OneOfferPerChain : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    [{"id":"tjek-eggs","heading":"Skrabeæg","description":"10 stk.",
                      "pricing":{"price":18,"pre_price":null,"currency":"DKK"},
                      "run_from":"2026-11-14T23:00:00+0000","run_till":"2026-12-20T22:59:59+0000","dealer_id":"x"}]
                    """, Encoding.UTF8, "application/json"),
            });
    }
}
