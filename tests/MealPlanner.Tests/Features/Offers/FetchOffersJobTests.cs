using System.Net;
using System.Text;
using MealPlanner.Api.Common.Tjek;
using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.LocalOffers;
using MealPlanner.Api.Features.Offers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MealPlanner.Tests.Features.Offers;

/// <summary>The Tjek fetch only reads, changes and deletes Tjek rows; local offers are another source.</summary>
public class FetchOffersJobTests : IDisposable
{
    // REMA's egg offer from Tjek, valid 31/10 to 6/11.
    private const string OfferJson = """
        [{"id":"tjek-egg","heading":"Skrabeæg","description":"10 stk.",
          "pricing":{"price":18,"pre_price":null,"currency":"DKK"},
          "run_from":"2026-10-30T23:00:00+0000","run_till":"2026-11-06T22:59:59+0000","dealer_id":"dealer-REMA 1000",
          "catalog_id":"C7gy7oO9","dealer":{"markets":[{"slug":"REMA-1000"}]}}]
        """;

    private static readonly DateTimeOffset EggFrom = new(2026, 10, 30, 23, 0, 0, TimeSpan.Zero);

    private readonly TestDb testDb = new();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 11, 2, 10, 0, 0, TimeSpan.Zero));
    private readonly TestJobClient jobs = new();
    private readonly int remaId;
    private readonly int milkId;
    private readonly int eggsId;

    public FetchOffersJobTests()
    {
        remaId = testDb.SeedHousehold("REMA 1000").Stores["REMA 1000"];
        milkId = testDb.SeedIngredient("Mælk");
        eggsId = testDb.SeedIngredient("Skrabeæg");
    }

    public void Dispose() => testDb.Dispose();

    [Fact]
    public async Task Local_rows_are_neither_deleted_rematched_nor_taken_for_duplicates()
    {
        int expiredLocal, lookalikeLocal;
        using (var db = testDb.NewContext())
        {
            var expired = LocalRow("Mælk", 7.99m, clock.Now.AddDays(-50), clock.Now.AddDays(-40));
            // Same store, heading, price and start as the Tjek offer: the Tjek fetch must still add its own row.
            var lookalike = LocalRow("Skrabeæg", 18m, EggFrom, EggFrom.AddDays(7));
            // Old Tjek row: the fetch deletes it as before.
            db.Offers.Add(new Offer
            {
                TjekId = "tjek-old", StoreId = remaId, Heading = "Gammelt tilbud", Price = 10m,
                ValidFrom = clock.Now.AddDays(-50), ValidTo = clock.Now.AddDays(-40),
            });
            db.Offers.AddRange(expired, lookalike);
            await db.SaveChangesAsync(Ct);
            (expiredLocal, lookalikeLocal) = (expired.Id, lookalike.Id);
        }

        await RunAsync();

        using var check = testDb.NewContext();
        var offers = await check.Offers.Include(o => o.Ingredients).ToListAsync(Ct);
        Assert.Equal(["tjek-egg"], offers.Where(o => o.Source == OfferSource.Tjek).Select(o => o.TjekId));
        var tjekEgg = offers.Single(o => o.TjekId == "tjek-egg");
        Assert.Equal([eggsId], tjekEgg.Ingredients.Select(i => i.IngredientId));

        Assert.Equal([expiredLocal, lookalikeLocal], offers.Where(o => o.Source == OfferSource.Local).Select(o => o.Id).Order());
        // Not matched again: the keyword "skrabeæg" would have replaced milk on the look-alike row.
        Assert.All(offers.Where(o => o.Source == OfferSource.Local),
            o => Assert.Equal([milkId], o.Ingredients.Select(i => i.IngredientId)));
    }

    [Fact]
    public async Task Queues_local_offers_after_the_fetch()
    {
        await RunAsync();

        Assert.Equal(1, jobs.Queued<MaterializeLocalOffersJob>());
    }

    [Fact]
    public async Task Saves_the_link_to_the_offer_in_the_catalogue()
    {
        await RunAsync();

        using var check = testDb.NewContext();
        var egg = await check.Offers.SingleAsync(o => o.TjekId == "tjek-egg", Ct);
        Assert.Equal("https://etilbudsavis.dk/REMA-1000?publication=C7gy7oO9&offer=tjek-egg", egg.CatalogLink);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Not marked as mapped by hand, so only the source keeps the matcher away.
    private Offer LocalRow(string heading, decimal price, DateTimeOffset from, DateTimeOffset to) => new()
    {
        Source = OfferSource.Local, StoreId = remaId, Heading = heading, Price = price, ValidFrom = from, ValidTo = to,
        Ingredients = [new OfferIngredient { IngredientId = milkId }],
        LocalOffer = new LocalOffer
        {
            StoreId = remaId, Heading = heading, IngredientId = milkId, Price = price,
            ValidFrom = new DateOnly(2026, 9, 1), CreatedUtc = clock.Now, LastConfirmedUtc = clock.Now,
        },
    };

    private async Task RunAsync()
    {
        using var db = testDb.NewContext();
        var tjek = new TjekClient(new HttpClient(new StaticHandler()) { BaseAddress = new Uri(TjekClient.BaseAddress) });
        await new FetchOffersJob(db, tjek, jobs, clock, NullLogger<FetchOffersJob>.Instance).RunAsync(Ct);
    }

    private sealed class StaticHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(OfferJson, Encoding.UTF8, "application/json"),
            });
    }
}
