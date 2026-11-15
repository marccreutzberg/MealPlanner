namespace MealPlanner.Api.Domain;

public class ShoppingListItem
{
    public int Id { get; set; }
    public int ShoppingListId { get; set; }
    public ShoppingList ShoppingList { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? Quantity { get; set; }

    /// <summary>Brand or variant that narrows the match, e.g. "Castello" or "rigtigt smør, ikke smørbar".</summary>
    public string? Variant { get; set; }

    /// <summary>Groups items on the trip, e.g. "Bagning". Comes from a recipe or is set by hand.</summary>
    public string? Tag { get; set; }

    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    public int? IngredientId { get; set; }
    public Ingredient? Ingredient { get; set; }

    /// <summary>Store chosen by the trip planner.</summary>
    public int? PlannedStoreId { get; set; }
    public Store? PlannedStore { get; set; }

    /// <summary>Store the item is flagged to. Always wins over the trip planner.</summary>
    public int? FlaggedStoreId { get; set; }
    public Store? FlaggedStore { get; set; }
    public StoreFlagSource? FlagSource { get; set; }

    /// <summary>
    /// The offer chosen for the item: the one it was added from or picked among the alternatives. Set only with
    /// <see cref="StoreFlagSource.Offer"/>; the automatic choice never replaces it. When it is no longer valid the item
    /// goes back to the automatic choice.
    /// </summary>
    public int? OfferId { get; set; }
    public Offer? Offer { get; set; }

    public bool IsBought { get; set; }
    public DateTimeOffset? BoughtAt { get; set; }
    public string? AddedByUserId { get; set; }
    public User? AddedByUser { get; set; }
    public DateTimeOffset AddedAt { get; set; }

    public void FlagTo(int storeId, StoreFlagSource source, int? offerId = null)
    {
        FlaggedStoreId = storeId;
        FlagSource = source;
        OfferId = source == StoreFlagSource.Offer ? offerId : null;
    }

    public void ClearFlag()
    {
        FlaggedStoreId = null;
        FlagSource = null;
        OfferId = null;
    }

    /// <summary>One of the item's alternatives, chosen by hand: the item goes to that offer's store.</summary>
    public void SelectOffer(int offerId, int storeId) => FlagTo(storeId, StoreFlagSource.Offer, offerId);

    /// <summary>"Intet tilbud": bought in <paramref name="storeId"/> at the normal price; no offer is picked for it.</summary>
    public void SelectNoOffer(int storeId) => FlagTo(storeId, StoreFlagSource.NoOffer);

    /// <summary>True when the item has an offer or "no offer" chosen by hand.</summary>
    public bool HasOfferChoice => FlagSource is StoreFlagSource.Offer or StoreFlagSource.NoOffer;

    /// <summary>
    /// Drops an offer choice whose offer is no longer valid (<paramref name="isValid"/> says no), so the automatic
    /// choice takes over again. Returns true when the item changed.
    /// </summary>
    public bool DropExpiredOffer(Func<int, bool> isValid)
    {
        if (FlagSource != StoreFlagSource.Offer || OfferId is { } id && isValid(id)) return false;
        ClearFlag();
        return true;
    }

    /// <summary>Marks the item bought and returns the purchase to remember for the buying rhythm.</summary>
    public PurchaseHistoryEntry MarkBought(int householdId, int? storeId, decimal? price, DateTimeOffset now)
    {
        IsBought = true;
        BoughtAt = now;
        return new PurchaseHistoryEntry
        {
            HouseholdId = householdId,
            ItemName = Name,
            Quantity = Quantity,
            StoreId = storeId ?? FlaggedStoreId ?? PlannedStoreId,
            Price = price,
            BoughtAt = now,
        };
    }

    public void MarkNotBought()
    {
        IsBought = false;
        BoughtAt = null;
    }

    /// <summary>The same item added twice: one line with the amounts added up ("250 g" + "175 g" = "425 g").</summary>
    public void AddQuantity(string? quantity) => Quantity = Domain.Quantity.Combine(Quantity, quantity);
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<StoreFlagSource>))]
public enum StoreFlagSource
{
    Manual,
    /// <summary>An offer chosen for the item; <see cref="ShoppingListItem.OfferId"/> names it.</summary>
    Offer,
    Preference,
    /// <summary>"Intet tilbud": the store is chosen, but no offer is used for the item.</summary>
    NoOffer,
}
