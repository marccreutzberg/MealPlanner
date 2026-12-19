using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.Offers;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Tests.Common;

/// <summary>
/// Thansen and Jem &amp; Fix sell toilet paper and batteries, not food: their "ICEBERG" is a firework, never a lettuce.
/// </summary>
public class NonGroceryStoreTests : IDisposable
{
    private readonly TestDb testDb = new();
    private readonly Dictionary<string, int> stores;
    private readonly int lettuceId, toiletPaperId;

    public NonGroceryStoreTests()
    {
        (_, stores) = testDb.SeedHousehold("REMA 1000", "Thansen");
        using var db = testDb.NewContext();
        db.Stores.Single(s => s.Id == stores["Thansen"]).SellsGroceries = false;
        var lettuce = Ingredient("Icebergsalat", "iceberg", new Category { Name = "Frugt og grønt", Color = "#000" });
        var toiletPaper = Ingredient("Toiletpapir", "toiletpapir", new Category { Name = "Husholdning", Color = "#000" });
        db.Ingredients.AddRange(lettuce, toiletPaper);
        db.SaveChanges();
        (lettuceId, toiletPaperId) = (lettuce.Id, toiletPaper.Id);
    }

    public void Dispose() => testDb.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Offers_from_stores_without_groceries_only_get_non_food()
    {
        var firework = SeedOffer("Thansen", "ICEBERG", "30 skuds viftebatteri");
        var paper = SeedOffer("Thansen", "Toiletpapir", "8 ruller");
        var lettuce = SeedOffer("REMA 1000", "ICEBERG", "Icebergsalat, Spanien");

        using (var db = testDb.NewContext()) await OfferRematcher.RematchAllAsync(db, Ct);

        Assert.Empty(await IngredientsOf(firework));
        Assert.Equal([toiletPaperId], await IngredientsOf(paper));
        Assert.Equal([lettuceId], await IngredientsOf(lettuce));
    }

    [Fact]
    public async Task Resetting_a_mapping_follows_the_same_rule()
    {
        var firework = SeedOffer("Thansen", "ICEBERG", "30 skuds viftebatteri", mappedTo: toiletPaperId);

        var result = await new ResetOfferMapping.Handler(testDb.NewContext()).HandleAsync(firework, Ct);

        Assert.Empty(result.Value!.Ingredients);
        Assert.Empty(await IngredientsOf(firework));
    }

    private static Ingredient Ingredient(string name, string keyword, Category category) =>
        new() { Name = name, Category = category, Aliases = [new IngredientAlias { Text = keyword }] };

    private int SeedOffer(string store, string heading, string description, int? mappedTo = null)
    {
        using var db = testDb.NewContext();
        var offer = new Offer { TjekId = "tjek-" + store + heading, StoreId = stores[store] };
        offer.Update(heading, description, 10m, null, new DateTimeOffset(2026, 12, 14, 23, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 31, 23, 0, 0, TimeSpan.Zero));
        if (mappedTo is { } id) offer.MapManually([id]);
        db.Offers.Add(offer);
        db.SaveChanges();
        return offer.Id;
    }

    private async Task<List<int>> IngredientsOf(int offerId)
    {
        using var db = testDb.NewContext();
        return await db.Offers.Where(o => o.Id == offerId).SelectMany(o => o.Ingredients.Select(i => i.IngredientId))
            .ToListAsync(Ct);
    }
}
