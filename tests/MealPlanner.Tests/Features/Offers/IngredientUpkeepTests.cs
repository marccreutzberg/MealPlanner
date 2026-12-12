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

    [Fact]
    public async Task Removes_an_exclusion_and_rematches()
    {
        await AddAsync(new AddIngredient.Command("Kaffe", "Mejeri", Keywords: ["kaffekapsler"], Exclusions: ["kaffekapsler"]));
        var offerId = SeedOffer("Kaffekapsler 10 stk");

        var response = await RemoveWordsAsync(new RemoveIngredientWords.Command("kaffe", Exclusions: ["Kaffekapsler"]));

        Assert.Empty(response.Exclusions);
        Assert.Contains("kaffekapsler", response.Keywords);
        Assert.Empty(response.NotFound);
        using var db = testDb.NewContext();
        Assert.Equal(["Kaffe"], db.OfferIngredients.Where(x => x.OfferId == offerId).Select(x => x.Ingredient.Name));
    }

    [Fact]
    public async Task Words_that_are_not_there_are_reported()
    {
        await AddAsync(new AddIngredient.Command("Kaffe", "Mejeri", Keywords: ["kaffebønner"]));

        var response = await RemoveWordsAsync(new RemoveIngredientWords.Command("Kaffe", Keywords: ["kaffebønner", "xyz"],
            OfferExclusions: ["pant"]));

        Assert.Equal(["xyz", "pant"], response.NotFound);
        Assert.Equal(["kaffe"], response.Keywords);
    }

    [Fact]
    public async Task The_last_keyword_cannot_be_removed()
    {
        await AddAsync(new AddIngredient.Command("Kaffe", "Mejeri"));

        var result = await new RemoveIngredientWords.Handler(testDb.NewContext())
            .HandleAsync(new RemoveIngredientWords.Command("Kaffe", Keywords: ["kaffe"]), householdId, Ct);

        Assert.False(result.IsSuccess);
        Assert.Contains("last keyword", result.Error!.Message);
    }

    [Fact]
    public async Task Removing_words_from_an_unknown_ingredient_is_not_found()
    {
        var result = await new RemoveIngredientWords.Handler(testDb.NewContext())
            .HandleAsync(new RemoveIngredientWords.Command("Kafe", Keywords: ["x"]), householdId, Ct);

        Assert.False(result.IsSuccess);
        Assert.Equal(MealPlanner.Api.Common.Results.ErrorKind.NotFound, result.Error!.Kind);
    }

    [Fact]
    public async Task Merge_moves_words_lines_items_and_offers_then_deletes_the_source()
    {
        await AddAsync(new AddIngredient.Command("Skæreost", "Mejeri", Exclusions: ["smøre"]));
        await AddAsync(new AddIngredient.Command("Skiveost", "Mejeri"));
        var recipeId = await SaveRecipeAsync("Toast", "skæreost");
        var itemId = SeedListItem("Skæreost");
        var offerId = SeedOffer("Arla ost 300 g", ingredient: "Skæreost");
        var localId = await AddLocalOfferAsync("rema", "Skæreost");
        await PublishLocalOffersAsync();

        var response = await MergeAsync("skæreost", "Skiveost");

        Assert.Equal("Skiveost", response.Into);
        Assert.Contains("skæreost", response.Keywords);
        Assert.Contains("smøre", response.Exclusions);
        Assert.Equal((1, 1, 1, 0), (response.RecipeLinesMoved, response.ListItemsMoved, response.LocalOffersMoved, response.LocalOffersEnded));
        using var db = testDb.NewContext();
        var skive = db.Ingredients.Single(i => i.Name == "Skiveost").Id;
        Assert.False(db.Ingredients.Any(i => i.Name == "Skæreost"));
        Assert.Equal(skive, db.RecipeIngredients.Single(l => l.RecipeId == recipeId).IngredientId);
        Assert.Equal(skive, db.ShoppingListItems.Single(i => i.Id == itemId).IngredientId);
        Assert.Equal(skive, db.LocalOffers.Single(l => l.Id == localId).IngredientId);
        Assert.Equal([skive], db.OfferIngredients.Where(x => x.OfferId == offerId).Select(x => x.IngredientId));
        Assert.Equal([skive], db.OfferIngredients.Where(x => x.Offer.LocalOfferId == localId).Select(x => x.IngredientId));
        Assert.Equal(1, jobs.Queued<MealPlanner.Api.Features.LocalOffers.MaterializeLocalOffersJob>() - 1);
    }

    [Fact]
    public async Task Merge_ends_the_source_local_offer_where_the_target_already_has_one_in_that_store()
    {
        await AddAsync(new AddIngredient.Command("Skæreost", "Mejeri"));
        await AddAsync(new AddIngredient.Command("Skiveost", "Mejeri"));
        var rema = await AddLocalOfferAsync("rema", "Skæreost");
        var netto = await AddLocalOfferAsync("netto", "Skæreost");
        var target = await AddLocalOfferAsync("rema", "Skiveost");

        var response = await MergeAsync("Skæreost", "Skiveost");

        Assert.Equal((1, 1), (response.LocalOffersMoved, response.LocalOffersEnded));
        using var db = testDb.NewContext();
        Assert.NotNull(db.LocalOffers.Single(l => l.Id == rema).EndedUtc);
        Assert.Null(db.LocalOffers.Single(l => l.Id == netto).EndedUtc);
        Assert.Null(db.LocalOffers.Single(l => l.Id == target).EndedUtc);
    }

    [Fact]
    public async Task Merge_keeps_one_mapping_when_an_offer_had_both()
    {
        await AddAsync(new AddIngredient.Command("Skæreost", "Mejeri"));
        await AddAsync(new AddIngredient.Command("Skiveost", "Mejeri"));
        int offerId;
        using (var db = testDb.NewContext())
        {
            var ids = db.Ingredients.Where(i => i.Name == "Skæreost" || i.Name == "Skiveost").Select(i => i.Id).ToList();
            offerId = SeedOffer("Skære- eller skiveost");
            var offer = db.Offers.Single(o => o.Id == offerId);
            db.Entry(offer).Collection(o => o.Ingredients).Load();
            offer.MapManually(ids);
            db.SaveChanges();
        }

        await MergeAsync("Skæreost", "Skiveost");

        using var check = testDb.NewContext();
        Assert.Equal(["Skiveost"], check.OfferIngredients.Where(x => x.OfferId == offerId).Select(x => x.Ingredient.Name));
    }

    [Fact]
    public async Task Merge_into_itself_is_invalid()
    {
        await AddAsync(new AddIngredient.Command("Skiveost", "Mejeri"));

        var result = await new MergeIngredient.Handler(testDb.NewContext(), jobs, clock)
            .HandleAsync(new MergeIngredient.Command("skiveost", "Skiveost"), householdId, Ct);

        Assert.False(result.IsSuccess);
        using var db = testDb.NewContext();
        Assert.True(db.Ingredients.Any(i => i.Name == "Skiveost"));
    }

    [Fact]
    public async Task Delete_unlinks_lines_and_items_but_keeps_their_text()
    {
        await AddAsync(new AddIngredient.Command("Skæreost", "Mejeri"));
        var recipeId = await SaveRecipeAsync("Toast", "skæreost");
        var itemId = SeedListItem("Skæreost");

        var response = await DeleteAsync("Skæreost");

        Assert.Equal((1, 1), (response.RecipeLinesUnlinked, response.ListItemsUnlinked));
        using var db = testDb.NewContext();
        Assert.False(db.Ingredients.Any(i => i.Name == "Skæreost"));
        var line = db.RecipeIngredients.Single(l => l.RecipeId == recipeId);
        Assert.Equal(("skæreost", null), (line.Text, line.IngredientId));
        var item = db.ShoppingListItems.Single(i => i.Id == itemId);
        Assert.Equal(("Skæreost", null), (item.Name, item.IngredientId));
    }

    [Fact]
    public async Task Delete_removes_the_ingredient_from_matched_and_mapped_offers()
    {
        await AddAsync(new AddIngredient.Command("Skæreost", "Mejeri"));
        await AddAsync(new AddIngredient.Command("Skiveost", "Mejeri"));
        var matched = SeedOffer("Skæreost 450 g");
        var mapped = SeedOffer("Skære- eller skiveost");
        using (var db = testDb.NewContext())
        {
            var offer = db.Offers.Single(o => o.Id == mapped);
            db.Entry(offer).Collection(o => o.Ingredients).Load();
            offer.MapManually([.. db.Ingredients.Where(i => i.Name == "Skæreost" || i.Name == "Skiveost").Select(i => i.Id)]);
            db.SaveChanges();
        }
        await new AddIngredient.Handler(testDb.NewContext()).HandleAsync(new AddIngredient.Command("Skæreost", "Mejeri"), householdId, Ct);

        var response = await DeleteAsync("Skæreost");

        Assert.Equal(2, response.OffersUnmapped);
        using var check = testDb.NewContext();
        Assert.Empty(check.OfferIngredients.Where(x => x.OfferId == matched));
        Assert.Equal(["Skiveost"], check.OfferIngredients.Where(x => x.OfferId == mapped).Select(x => x.Ingredient.Name));
    }

    [Fact]
    public async Task Delete_is_refused_while_an_active_local_offer_uses_it()
    {
        await AddAsync(new AddIngredient.Command("Skæreost", "Mejeri"));
        await AddLocalOfferAsync("rema", "Skæreost");

        var result = await new DeleteIngredient.Handler(testDb.NewContext(), jobs, clock)
            .HandleAsync(new DeleteIngredient.Command("Skæreost"), householdId, Ct);

        Assert.False(result.IsSuccess);
        Assert.Contains("end_local_offer", result.Error!.Message);
        Assert.Contains("merge_ingredient", result.Error!.Message);
    }

    [Fact]
    public async Task Delete_takes_ended_local_offers_along()
    {
        await AddAsync(new AddIngredient.Command("Skæreost", "Mejeri"));
        var localId = await AddLocalOfferAsync("rema", "Skæreost");
        await new MealPlanner.Api.Features.LocalOffers.EndLocalOffer.Handler(testDb.NewContext(), jobs, clock).HandleAsync(localId, Ct);

        await DeleteAsync("Skæreost");

        using var db = testDb.NewContext();
        Assert.False(db.LocalOffers.Any(l => l.Id == localId));
    }

    [Fact]
    public async Task Delete_takes_local_offers_past_their_last_day_along()
    {
        await AddAsync(new AddIngredient.Command("Skæreost", "Mejeri"));
        var result = await new MealPlanner.Api.Features.LocalOffers.AddLocalOffer.Handler(testDb.NewContext(), jobs, clock)
            .HandleAsync(new(["rema"], "Skæreost", 30m, ValidTo: new DateOnly(2026, 12, 14)), householdId, Ct);
        var localId = result.Value!.Added.Single().Id;
        clock.Now = clock.Now.AddDays(5); // the offer ran until 14 December; nobody ended it

        await DeleteAsync("Skæreost");

        using var db = testDb.NewContext();
        Assert.False(db.LocalOffers.Any(l => l.Id == localId));
    }

    [Fact]
    public async Task Merge_warns_when_a_word_becomes_both_keyword_and_exclusion()
    {
        await AddAsync(new AddIngredient.Command("Skinkeost", "Mejeri", Keywords: ["skinke"]));
        await AddAsync(new AddIngredient.Command("Skiveost", "Mejeri", Exclusions: ["skinke"]));

        var response = await MergeAsync("Skinkeost", "Skiveost");

        Assert.Equal(["'skinke' is both a keyword and an exclusion"], response.Warnings);
    }

    private async Task<MergeIngredient.Response> MergeAsync(string from, string into)
    {
        var result = await new MergeIngredient.Handler(testDb.NewContext(), jobs, clock)
            .HandleAsync(new MergeIngredient.Command(from, into), householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<DeleteIngredient.Response> DeleteAsync(string name)
    {
        var result = await new DeleteIngredient.Handler(testDb.NewContext(), jobs, clock)
            .HandleAsync(new DeleteIngredient.Command(name), householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<int> AddLocalOfferAsync(string store, string ingredient)
    {
        var result = await new MealPlanner.Api.Features.LocalOffers.AddLocalOffer.Handler(testDb.NewContext(), jobs, clock)
            .HandleAsync(new(["" + store], ingredient, 30m), householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.Added.Single().Id;
    }

    private async Task PublishLocalOffersAsync() =>
        await new MealPlanner.Api.Features.LocalOffers.MaterializeLocalOffersJob(testDb.NewContext(), clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MealPlanner.Api.Features.LocalOffers.MaterializeLocalOffersJob>.Instance)
            .RunAsync(Ct);

    private int SeedListItem(string ingredient)
    {
        using var db = testDb.NewContext();
        var list = new MealPlanner.Api.Domain.ShoppingList
        {
            HouseholdId = householdId, Name = "Indkøb",
            Items = [new ShoppingListItem { Name = ingredient, IngredientId = db.Ingredients.Single(i => i.Name == ingredient).Id, AddedAt = clock.Now }],
        };
        db.ShoppingLists.Add(list);
        db.SaveChanges();
        return list.Items[0].Id;
    }

    private async Task<RemoveIngredientWords.Response> RemoveWordsAsync(RemoveIngredientWords.Command command)
    {
        var result = await new RemoveIngredientWords.Handler(testDb.NewContext()).HandleAsync(command, householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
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
