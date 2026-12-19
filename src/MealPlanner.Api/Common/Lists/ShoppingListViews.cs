using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Offers;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Common.Lists;

/// <summary>
/// The shopping list as the app and Claude see it: items with category, store flag and offer badge.
/// Shared by the shopping list slices and MCP tools.
/// </summary>
public static class ShoppingListViews
{
    // Data, not UI text: the name of the list created for a household.
    public const string DefaultListName = "Indkøbsliste";

    /// <param name="Price">What the household pays: the app or member price when there is one.</param>
    /// <param name="PriceWithoutApp">The price without the app, when <paramref name="AppLabel"/> is set and it differs.</param>
    /// <param name="AppLabel">"Lidl Plus", "Netto+" or "medlemspris" when the price needs the app or membership.</param>
    /// <param name="BuyCount">2 for "2 for 15"; <paramref name="Price"/> is then one piece's price.</param>
    public sealed record OfferBadge(int OfferId, string Store, string Heading, decimal Price, DateOnly LastValidDay,
        bool RequiresAppOrMembership, decimal? PriceWithoutApp = null, string? AppLabel = null, int BuyCount = 1)
    {
        public static OfferBadge From(OfferLookup.CurrentOffer offer) =>
            new(offer.Id, offer.StoreName, offer.Heading, offer.EffectivePrice, offer.LastValidDay, offer.RequiresAppOrMembership,
                offer.AppPrice is { } app && app < offer.Price ? OfferPricing.PerPiece(offer.Price, offer.BuyCount) : null,
                offer.AppLabel, offer.BuyCount);
    }

    public sealed record StoreFlag(int StoreId, string Store, StoreFlagSource Source, DateOnly? LastValidDay);

    /// <param name="HasOtherVariants">Offers fit the item when its variant is left out ("rugbrød Schulstad":
    /// MADVÆRKET), so there is something to choose between even when <paramref name="OfferCount"/> is 0.</param>
    public sealed record ItemDto(int Id, string Name, string? Quantity, string? Variant, string? Tag, int? CategoryId,
        string? Ingredient, bool IsBought, StoreFlag? Flag, OfferBadge? BestOffer, int OfferCount, bool IsPinned,
        bool HasOtherVariants = false);

    public sealed record CategoryDto(int Id, string Name, string Color, List<ItemDto> Items);

    public sealed record StoreDto(int Id, string Name, string Color, bool IsHomeStore, string? StopGroup);

    public sealed record CategoryRef(int Id, string Name, string Color);

    /// <param name="Categories">Categories with items still to buy, with those items.</param>
    /// <param name="AllCategories">Every category, for moving an item.</param>
    /// <param name="BoughtCount">Ticked items still on the list; they are fetched page by page (GetBought).</param>
    public sealed record ListDto(int Id, string Name, List<CategoryDto> Categories, List<StoreDto> Stores,
        List<CategoryRef> AllCategories, int BoughtCount);

    /// <summary>The household's one active list, created on first use.</summary>
    public static async Task<ShoppingList> GetActiveListAsync(AppDbContext db, int householdId, CancellationToken ct)
    {
        var list = await db.ShoppingLists.FirstOrDefaultAsync(l => l.HouseholdId == householdId && l.IsActive, ct);
        if (list is not null) return list;

        list = new ShoppingList { HouseholdId = householdId, Name = DefaultListName };
        db.ShoppingLists.Add(list);
        await db.SaveChangesAsync(ct);
        return list;
    }

    public static async Task<List<StoreDto>> LoadStoresAsync(AppDbContext db, int householdId, CancellationToken ct) =>
        await db.HouseholdStores
            .Where(h => h.HouseholdId == householdId && h.IsActive)
            .OrderByDescending(h => h.IsHomeStore).ThenBy(h => h.Store.Name)
            .Select(h => new StoreDto(h.StoreId, h.Store.Name, h.Store.Color, h.IsHomeStore, h.StopGroup))
            .ToListAsync(ct);

    public static ItemDto ToDto(ShoppingListItem item, OfferLookup offers, IReadOnlyDictionary<int, StoreDto> stores,
        IReadOnlyDictionary<int, string> ingredientNames, bool isPinned = false)
    {
        var choice = OfferChoice.Of(item, offers);
        var candidates = OfferChoice.Candidates(item, offers, choice);
        var best = choice.NoOffer ? null
            : choice.Offer ?? (choice.StoreId is { } flagged
                ? candidates.FirstOrDefault(o => o.StoreId == flagged)
                : candidates.FirstOrDefault());

        // An offer chosen by hand that has run out shows as no flag: the automatic choice is back.
        StoreFlag? flag = choice.StoreId is { } storeId && stores.TryGetValue(storeId, out var store)
            ? new StoreFlag(storeId, store.Name, item.FlagSource ?? StoreFlagSource.Manual, choice.Offer?.LastValidDay)
            : null;

        return new ItemDto(item.Id, item.Name, item.Quantity, item.Variant, item.Tag, item.CategoryId,
            item.IngredientId is { } ing ? ingredientNames.GetValueOrDefault(ing) : null, item.IsBought, flag,
            best is null ? null : OfferBadge.From(best),
            candidates.Count, isPinned,
            !item.IsBought && item.Variant is not null && offers.ForItem(item.IngredientId, item.Name, null, item.Quantity)
                .Any(o => candidates.All(c => c.Id != o.Id)));
    }

    /// <summary>
    /// What is still to buy, grouped by category in the home store's walking order. Bought items only count here:
    /// they pile up over time and nobody clears them.
    /// </summary>
    public static async Task<ListDto> LoadAsync(AppDbContext db, int householdId, TimeProvider clock, CancellationToken ct)
    {
        var list = await GetActiveListAsync(db, householdId, ct);
        var items = await db.ShoppingListItems.Where(i => i.ShoppingListId == list.Id && !i.IsBought)
            .OrderBy(i => i.AddedAt).ToListAsync(ct);
        var boughtCount = await db.ShoppingListItems.CountAsync(i => i.ShoppingListId == list.Id && i.IsBought, ct);
        var categories = await db.Categories.OrderBy(c => c.SortOrder).ToListAsync(ct);
        var stores = await LoadStoresAsync(db, householdId, ct);
        var offers = await OfferLookup.LoadAsync(db, householdId, DanishTime.Today(clock), ct);
        var ingredientNames = await LoadIngredientNamesAsync(db, items, ct);
        var storeById = stores.ToDictionary(s => s.Id);
        var fallback = categories.Last().Id;

        var pinned = (await db.PinnedItems.Where(p => p.HouseholdId == householdId).Select(p => p.ItemName).ToListAsync(ct))
            .Select(PurchaseRhythm.Key).ToHashSet();
        var dtos = items.Select(i => ToDto(i, offers, storeById, ingredientNames, pinned.Contains(PurchaseRhythm.Key(i.Name)))).ToList();
        return new ListDto(list.Id, list.Name,
            [.. categories
                .Select(c => new CategoryDto(c.Id, c.Name, c.Color, [.. dtos.Where(d => (d.CategoryId ?? fallback) == c.Id)]))
                .Where(c => c.Items.Count > 0)],
            stores,
            [.. categories.Select(c => new CategoryRef(c.Id, c.Name, c.Color))],
            boughtCount);
    }

    public static async Task<Dictionary<int, string>> LoadIngredientNamesAsync(AppDbContext db,
        IEnumerable<ShoppingListItem> items, CancellationToken ct)
    {
        var ids = items.Where(i => i.IngredientId != null).Select(i => i.IngredientId!.Value).Distinct().ToList();
        return await db.Ingredients.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Name, ct);
    }
}
