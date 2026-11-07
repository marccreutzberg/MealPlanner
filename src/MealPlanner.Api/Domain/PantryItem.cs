namespace MealPlanner.Api.Domain;

/// <summary>
/// A basic the household always has at home ("har vi altid": salt, olie, mel). Recipe lines for it start unticked
/// when a dish goes in the basket, so they are not bought by habit.
/// </summary>
public class PantryItem
{
    public int Id { get; set; }
    public int HouseholdId { get; set; }
    public Household Household { get; set; } = null!;
    public string Name { get; set; } = "";
}
