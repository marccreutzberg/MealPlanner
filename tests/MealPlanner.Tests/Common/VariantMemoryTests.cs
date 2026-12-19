using MealPlanner.Api.Common.Categories;
using MealPlanner.Api.Common.Lists;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Tests.Common;

/// <summary>
/// "Rugbrød: vi køber Schulstad": the brand of the chosen offer becomes the item's variant and comes back the next time
/// the item is put on the list.
/// </summary>
public class VariantMemoryTests : IDisposable
{
    private readonly TestDb testDb = new();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
    private readonly int householdId;
    private readonly string userId;

    public VariantMemoryTests()
    {
        (householdId, _) = testDb.SeedHousehold("REMA 1000", "Lidl");
        using var db = testDb.NewContext();
        var user = new User { UserName = "test", DisplayName = "Test", HouseholdId = householdId };
        db.Users.Add(user);
        db.Categories.Add(new Category { Name = CategoryClassifier.FallbackCategory, Color = "#fff" });
        db.SaveChanges();
        userId = user.Id;
    }

    public void Dispose() => testDb.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("SCHULSTAD Rugbrød, boller eller sandwichbrød", "Rugbrød", "Schulstad")]
    [InlineData("Schulstad Det Gode brød", "Rugbrød", "Schulstad")]
    [InlineData("MADVÆRKET Solsikkerugbrød", "Rugbrød", "Madværket")]
    [InlineData("Irma rugbrød", "Rugbrød", "Irma")]
    [InlineData("Softkerne- eller græskar-solsikke rugbrød", "Rugbrød", null)]
    [InlineData("Rugbrød fra bageren", "Rugbrød", null)]
    [InlineData("Dr. Oetker dessert, Milka el. Oreo snack", "Skyr", null)]
    public void Brand_is_the_first_word_of_the_heading(string heading, string itemName, string? brand) =>
        Assert.Equal(brand, VariantMemory.BrandOf(heading, itemName));

    [Fact]
    public async Task Remembered_variant_comes_back_when_the_item_is_added_again()
    {
        await RememberAsync("Rugbrød", "Schulstad");

        var item = await AddAsync(new("rugbrød"));

        Assert.Equal("Schulstad", item.Variant);
    }

    [Fact]
    public async Task A_variant_given_when_adding_wins_over_the_remembered_one()
    {
        await RememberAsync("Rugbrød", "Schulstad");

        var item = await AddAsync(new("Rugbrød", Variant: "Kohberg"));

        Assert.Equal("Kohberg", item.Variant);
    }

    [Fact]
    public async Task Remembering_no_variant_forgets_it()
    {
        await RememberAsync("Rugbrød", "Schulstad");
        await RememberAsync("Rugbrød", null);

        var item = await AddAsync(new("Rugbrød"));

        Assert.Null(item.Variant);
        using var db = testDb.NewContext();
        Assert.Empty(await db.ItemVariantPreferences.ToListAsync(Ct));
    }

    private async Task RememberAsync(string itemName, string? variant)
    {
        using var db = testDb.NewContext();
        await VariantMemory.RememberAsync(db, householdId, itemName, variant, Ct);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<ShoppingListItem> AddAsync(ShoppingListWriter.NewItem item)
    {
        using var db = testDb.NewContext();
        var result = await new ShoppingListWriter(db, clock).AddAsync([item], householdId, userId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.Items.Single();
    }
}
