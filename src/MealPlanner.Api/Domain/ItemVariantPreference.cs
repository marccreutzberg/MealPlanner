namespace MealPlanner.Api.Domain;

/// <summary>Standing variant, e.g. "rugbrød: Schulstad". Applied whenever the item is added without one.</summary>
public class ItemVariantPreference
{
    public int Id { get; set; }
    public int HouseholdId { get; set; }
    public Household Household { get; set; } = null!;

    /// <summary>The item name, normalized like <see cref="ItemStorePreference.ItemName"/>.</summary>
    public string ItemName { get; set; } = "";
    public string Variant { get; set; } = "";
}
