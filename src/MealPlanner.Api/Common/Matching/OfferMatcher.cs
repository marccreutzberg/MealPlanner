using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Common.Matching;

/// <summary>
/// Matches offers to ingredients with the shared dictionary, like the daily fetch. Offers from stores that sell no
/// groceries (Thansen, Jem &amp; Fix) only get non-food ingredients: their "ICEBERG" is a firework, their toilet paper is
/// toilet paper.
/// </summary>
public sealed class OfferMatcher
{
    /// <summary>Categories a store without groceries may match: toilet paper, batteries, shampoo, flowers.</summary>
    public static readonly string[] NonFoodCategories = ["Husholdning", "Personlig pleje", "Andet"];

    private readonly IngredientMatcher matcher;
    private readonly HashSet<int> nonGroceryStoreIds;
    private readonly HashSet<int> nonFoodIngredientIds;

    private OfferMatcher(IngredientMatcher matcher, HashSet<int> nonGroceryStoreIds, HashSet<int> nonFoodIngredientIds) =>
        (this.matcher, this.nonGroceryStoreIds, this.nonFoodIngredientIds) = (matcher, nonGroceryStoreIds, nonFoodIngredientIds);

    public static async Task<OfferMatcher> LoadAsync(AppDbContext db, CancellationToken ct)
    {
        // Offers are shared, so the shared dictionary decides.
        var matcher = await IngredientMatcher.LoadAsync(db, householdId: null, ct);
        var stores = await db.Stores.Where(s => !s.SellsGroceries).Select(s => s.Id).ToListAsync(ct);
        var nonFood = await db.Ingredients.Where(i => NonFoodCategories.Contains(i.Category.Name)).Select(i => i.Id)
            .ToListAsync(ct);
        return new OfferMatcher(matcher, [.. stores], [.. nonFood]);
    }

    public List<int> Match(Offer offer)
    {
        var ids = matcher.Match(offer.Heading, offer.Description);
        return nonGroceryStoreIds.Contains(offer.StoreId) ? ids.Where(nonFoodIngredientIds.Contains).ToList() : ids;
    }
}
