using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.Offers;
using MealPlanner.Api.Features.ShoppingList;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Tests.Features;

/// <summary>Undoing what a person or the app decided: an offer mapped by hand, learned categories, stores and brands.</summary>
public class ResetAndLearnedTests : IDisposable
{
    private readonly TestDb testDb = new();
    private readonly int householdId, otherHouseholdId;
    private readonly Dictionary<string, int> stores;
    private readonly int skyrId, milkId;

    public ResetAndLearnedTests()
    {
        (householdId, stores) = testDb.SeedHousehold("REMA 1000", "Netto");
        (otherHouseholdId, _) = testDb.SeedHousehold("Lidl");
        skyrId = testDb.SeedIngredient("Skyr");
        milkId = testDb.SeedIngredient("Mælk");
    }

    public void Dispose() => testDb.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Resetting_a_mapping_lets_the_matcher_choose_again()
    {
        var offerId = SeedOffer("Cheasy skyr", OfferSource.Tjek, mappedTo: milkId);

        var result = await new ResetOfferMapping.Handler(testDb.NewContext()).HandleAsync(offerId, Ct);

        Assert.Equal(["Skyr"], result.Value!.Ingredients);
        using var db = testDb.NewContext();
        var offer = await db.Offers.Include(o => o.Ingredients).SingleAsync(o => o.Id == offerId, Ct);
        Assert.False(offer.IsManuallyMapped);
        Assert.Equal([skyrId], offer.Ingredients.Select(i => i.IngredientId));
    }

    [Fact]
    public async Task A_local_offer_keeps_its_ingredient()
    {
        var offerId = SeedOffer("Skyr fra gården", OfferSource.Local, mappedTo: milkId);

        var result = await new ResetOfferMapping.Handler(testDb.NewContext()).HandleAsync(offerId, Ct);

        Assert.Equal(ErrorKind.Invalid, result.Error!.Kind);
        using var db = testDb.NewContext();
        Assert.True((await db.Offers.SingleAsync(o => o.Id == offerId, Ct)).IsManuallyMapped);
    }

    [Fact]
    public async Task Learned_lists_the_households_categories_stores_and_brands()
    {
        SeedLearned();

        var learned = await LearnedHandler().ListAsync(householdId, Ct);

        Assert.Equal([("bleer", "Mejeri")], learned.Categories.Select(c => (c.Term, c.Category)));
        Assert.Equal([("bleer", "Netto")], learned.Stores.Select(s => (s.ItemName, s.Store)));
        Assert.Equal([("rugbrød", "Schulstad")], learned.Variants.Select(v => (v.ItemName, v.Variant)));
    }

    [Theory]
    [InlineData(Learned.Kind.Category, "Bleer")]
    [InlineData(Learned.Kind.Store, "BLEER")]
    [InlineData(Learned.Kind.Variant, "Rugbrød")]
    public async Task Forgetting_removes_only_that_one(Learned.Kind kind, string name)
    {
        SeedLearned();

        Assert.True((await LearnedHandler().ForgetAsync(householdId, kind, name, Ct)).IsSuccess);

        var left = await LearnedHandler().ListAsync(householdId, Ct);
        Assert.Equal(2, new[] { left.Categories.Count, left.Stores.Count, left.Variants.Count }.Sum());
        Assert.Equal(ErrorKind.NotFound, (await LearnedHandler().ForgetAsync(householdId, kind, name, Ct)).Error!.Kind);
    }

    [Fact]
    public async Task Shared_rules_and_other_households_cannot_be_forgotten()
    {
        SeedLearned();

        Assert.Equal(ErrorKind.NotFound, (await LearnedHandler().ForgetAsync(householdId, Learned.Kind.Category, "mælk", Ct)).Error!.Kind);
        Assert.Equal(ErrorKind.NotFound, (await LearnedHandler().ForgetAsync(otherHouseholdId, Learned.Kind.Variant, "rugbrød", Ct)).Error!.Kind);
    }

    [Theory]
    [InlineData("category", Learned.Kind.Category)]
    [InlineData("Store", Learned.Kind.Store)]
    [InlineData("VARIANT", Learned.Kind.Variant)]
    public void The_kind_is_read_in_any_case(string text, Learned.Kind kind)
    {
        Assert.True(Learned.TryParseKind(text, out var parsed));
        Assert.Equal(kind, parsed);
    }

    [Theory]
    [InlineData("7")]
    [InlineData("brand")]
    [InlineData("")]
    public void Numbers_and_unknown_kinds_are_refused(string text) => Assert.False(Learned.TryParseKind(text, out _));

    private Learned.Handler LearnedHandler() => new(testDb.NewContext());

    private void SeedLearned()
    {
        using var db = testDb.NewContext();
        var category = db.Categories.First();
        db.CategoryRules.AddRange(
            new CategoryRule { Term = "bleer", CategoryId = category.Id, HouseholdId = householdId, IsLearned = true },
            new CategoryRule { Term = "mælk", CategoryId = category.Id });
        db.ItemStorePreferences.Add(new ItemStorePreference { HouseholdId = householdId, ItemName = "bleer", StoreId = stores["Netto"] });
        db.ItemVariantPreferences.Add(new ItemVariantPreference { HouseholdId = householdId, ItemName = "rugbrød", Variant = "Schulstad" });
        db.SaveChanges();
    }

    private int SeedOffer(string heading, OfferSource source, int mappedTo)
    {
        using var db = testDb.NewContext();
        var offer = new Offer { TjekId = "tjek-" + heading, StoreId = stores["REMA 1000"], Source = source };
        offer.Update(heading, null, 10m, null, new DateTimeOffset(2026, 12, 14, 23, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 24, 23, 0, 0, TimeSpan.Zero));
        offer.MapManually([mappedTo]);
        db.Offers.Add(offer);
        db.SaveChanges();
        return offer.Id;
    }
}
