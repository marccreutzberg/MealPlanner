using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.Offers;
using MealPlanner.Api.Features.Recipes;

namespace MealPlanner.Tests.Features.Offers;

/// <summary>Seeing, fixing, merging and deleting ingredients, so Claude can keep them free of duplicates.</summary>
public class IngredientUpkeepTests : IDisposable
{
    private readonly TestDb testDb = new();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));
    private readonly TestJobClient jobs = new();
    private readonly int householdId;
    private readonly Dictionary<string, int> stores;

    public IngredientUpkeepTests()
    {
        (householdId, stores) = testDb.SeedHousehold("REMA 1000", "Netto");
        testDb.SeedIngredient("Mælk"); // creates the category "Mejeri"
    }

    public void Dispose() => testDb.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lists_words_and_usage_sorted_by_name()
    {
        await AddAsync(new AddIngredient.Command("Skæreost", "Mejeri"));
        await AddAsync(new AddIngredient.Command("Skiveost", "Mejeri", Exclusions: ["smøreost"]));
        SeedOffer("Skiveost 45+ 300 g", ingredient: "Skiveost");
        await SaveRecipeAsync("Toast", "skæreost");

        var list = await ListAsync();

        Assert.Equal(["Mælk", "Skiveost", "Skæreost"], list.Ingredients.Select(i => i.Name));
        var skive = list.Ingredients.Single(i => i.Name == "Skiveost");
        Assert.Equal(["skiveost"], skive.Keywords);
        Assert.Equal(["smøreost"], skive.Exclusions);
        Assert.Equal("Mejeri", skive.Category);
        Assert.True(skive.IsShared);
        Assert.Equal(1, skive.OffersThisWeek);
        Assert.Equal(1, list.Ingredients.Single(i => i.Name == "Skæreost").RecipeLines);
    }

    [Fact]
    public async Task Text_filters_on_name_and_keywords()
    {
        await AddAsync(new AddIngredient.Command("Skiveost", "Mejeri", Keywords: ["ost i skiver"]));
        await AddAsync(new AddIngredient.Command("Smør", "Mejeri"));

        Assert.Equal(["Skiveost"], (await ListAsync("skiver")).Ingredients.Select(i => i.Name));
    }

    [Fact]
    public async Task Other_households_ingredients_are_left_out()
    {
        using (var db = testDb.NewContext())
        {
            var other = new Household { Name = "Andre", Latitude = 55, Longitude = 10, RadiusMeters = 1000 };
            db.Households.Add(other);
            db.Ingredients.Add(new Ingredient { Name = "Hemmelig", Household = other, Category = db.Categories.First() });
            await db.SaveChangesAsync(Ct);
        }

        Assert.DoesNotContain("Hemmelig", (await ListAsync()).Ingredients.Select(i => i.Name));
    }

    [Fact]
    public async Task Add_warns_when_a_word_is_both_keyword_and_exclusion()
    {
        await AddAsync(new AddIngredient.Command("Kaffe", "Mejeri", Keywords: ["kaffekapsler"]));

        var response = await AddAsync(new AddIngredient.Command("Kaffe", "Mejeri", Exclusions: ["kaffekapsler"]));

        Assert.Equal(["'kaffekapsler' is both a keyword and an exclusion"], response.Warnings);
        Assert.Equal(["kaffekapsler"], (await ListAsync("kaffe")).Ingredients.Single().Conflicts);
    }

    private async Task<AddIngredient.Response> AddAsync(AddIngredient.Command command)
    {
        var result = await new AddIngredient.Handler(testDb.NewContext()).HandleAsync(command, householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<ListIngredients.Response> ListAsync(string? text = null)
    {
        var result = await new ListIngredients.Handler(testDb.NewContext(), clock)
            .HandleAsync(new ListIngredients.Query(text), householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    /// <summary>A Tjek offer valid this week, mapped by hand to <paramref name="ingredient"/> when given.</summary>
    private int SeedOffer(string heading, string? ingredient = null, string store = "REMA 1000", string? description = null)
    {
        using var db = testDb.NewContext();
        var offer = new Offer { TjekId = Guid.NewGuid().ToString(), StoreId = stores[store] };
        offer.Update(heading, description, 20m, null, new DateTimeOffset(2026, 12, 10, 23, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 16, 23, 0, 0, TimeSpan.Zero));
        if (ingredient is not null) offer.MapManually([db.Ingredients.Single(i => i.Name == ingredient).Id]);
        db.Offers.Add(offer);
        db.SaveChanges();
        return offer.Id;
    }

    private async Task<int> SaveRecipeAsync(string name, string line)
    {
        var result = await new AddRecipe.Handler(testDb.NewContext())
            .HandleAsync(new AddRecipe.Command(name, 4, 20, true, [new(line, "200 g", IsMain: true)]), householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.Recipe.Id;
    }
}
