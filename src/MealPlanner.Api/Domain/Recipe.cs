namespace MealPlanner.Api.Domain;

/// <summary>A dish the household eats. In v1 Claude writes the recipes (spec 5); names are unique per household.</summary>
public class Recipe
{
    public int Id { get; set; }
    public int HouseholdId { get; set; }
    public Household Household { get; set; } = null!;
    public string Name { get; set; } = "";
    public int Servings { get; set; }
    public int TotalMinutes { get; set; }
    public bool IsChildFriendly { get; set; }
    public string? Method { get; set; }
    public List<RecipeIngredient> Ingredients { get; set; } = [];

    /// <summary>
    /// The household's rye bread day ("rugbrødsdag"): a fixed list of what is bought for it. Never suggested as a dish
    /// and never "eaten too recently".
    /// </summary>
    public bool IsBreadDay { get; set; }

    /// <summary>
    /// Tilbehør: a dressing, sauce or side ("chilimayo") kept for its ingredients, not a dinner. Never suggested and not
    /// chosen for a day, but it can go in the basket on its own.
    /// </summary>
    public bool IsSide { get; set; }

    /// <summary>The last day the dish went in the basket on its own, outside the meal plan.</summary>
    public DateOnly? LastCookedOn { get; set; }

    /// <summary>
    /// The last day the household had the dish: a past day on the meal plan or <see cref="LastCookedOn"/>,
    /// whichever is later. Null when never.
    /// </summary>
    public static DateOnly? LastEaten(IEnumerable<DateOnly> planDays, DateOnly? cookedOn, DateOnly today)
    {
        var fromPlan = planDays.Where(d => d <= today).DefaultIfEmpty().Max();
        DateOnly? last = fromPlan == default ? null : fromPlan;
        return cookedOn is { } c && c <= today && (last is null || c > last) ? c : last;
    }

    /// <summary>Replaces everything but the identity, so Claude can correct a recipe by saving it again.</summary>
    public void Update(string name, int servings, int totalMinutes, bool isChildFriendly, string? method,
        IEnumerable<RecipeIngredient> ingredients, bool isSide = false)
    {
        Name = name;
        IsSide = isSide;
        Servings = servings;
        TotalMinutes = totalMinutes;
        IsChildFriendly = isChildFriendly;
        Method = string.IsNullOrWhiteSpace(method) ? null : method.Trim();
        Ingredients.Clear();
        Ingredients.AddRange(ingredients);
    }

    public IEnumerable<RecipeIngredient> MainIngredients => Ingredients.Where(i => i.IsMain);
}
