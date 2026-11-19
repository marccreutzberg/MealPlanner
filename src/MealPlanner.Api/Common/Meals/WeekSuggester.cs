namespace MealPlanner.Api.Common.Meals;

/// <summary>
/// "Foreslå ugen": picks the week's two dishes from the household's own recipes and lays them out on the week template
/// (spec: two dishes a week plus a rye bread day). Dishes eaten within the household's repeat window or planned in
/// another week are left out; the best saving on the offers wins, and on a tie the dish not had for longest. Dish 2 does
/// not share a main ingredient with dish 1 when another dish can avoid it. Nothing is saved. Pure; no database.
/// </summary>
public static class WeekSuggester
{
    private const int MaxAlternatives = 10;

    public sealed record Day(DateOnly Date, WeekTemplate.Slot Slot, int? RecipeId, string? Recipe);

    /// <param name="Alternatives">Other dishes to swap in, best first.</param>
    /// <param name="RepeatRuleRelaxed">Too few dishes were rested, so recently eaten ones were used.</param>
    public sealed record Proposal(DateOnly WeekStart, List<Day> Days, RecipeCatalog.Card? Dish1, RecipeCatalog.Card? Dish2,
        RecipeCatalog.Card? BreadDay, List<RecipeCatalog.Card> Alternatives, bool RepeatRuleRelaxed);

    public static Proposal Suggest(WeekTemplate.Slot[] slots, DateOnly weekStart, IReadOnlyList<RecipeCatalog.Card> recipes,
        DateOnly today, int repeatAfterDays)
    {
        var weekEnd = weekStart.AddDays(6);
        var dishes = recipes.Where(r => !r.IsBreadDay && !r.IsSide).ToList();
        bool Rested(RecipeCatalog.Card r) => r.LastEaten is null || r.LastEaten <= today.AddDays(-repeatAfterDays);
        bool PlannedElsewhere(RecipeCatalog.Card r) => r.PlannedOn is { } p && (p < weekStart || p > weekEnd);

        var needed = slots.Contains(WeekTemplate.Slot.Dish2) ? 2 : slots.Contains(WeekTemplate.Slot.Dish1) ? 1 : 0;
        var ranked = Rank(dishes.Where(r => Rested(r) && !PlannedElsewhere(r)));
        var relaxed = false;
        if (ranked.Count < needed)
        {
            // Better a dish from three weeks ago than an empty day: the longest rested first.
            relaxed = dishes.Count > ranked.Count;
            ranked = [.. ranked, .. dishes.Except(ranked).OrderBy(r => r.LastEaten ?? DateOnly.MinValue).ThenByDescending(r => r.Saving)];
        }

        var dish1 = slots.Contains(WeekTemplate.Slot.Dish1) ? ranked.FirstOrDefault() : null;
        var dish2 = slots.Contains(WeekTemplate.Slot.Dish2)
            ? ranked.Where(r => r != dish1).OrderBy(r => SharesMain(r, dish1) ? 1 : 0).FirstOrDefault()
            : null;
        var bread = recipes.FirstOrDefault(r => r.IsBreadDay);

        var days = slots.Select((slot, i) =>
        {
            var recipe = slot switch
            {
                WeekTemplate.Slot.Dish1 => dish1,
                WeekTemplate.Slot.Dish2 => dish2,
                WeekTemplate.Slot.BreadDay => bread,
                _ => null,
            };
            return new Day(weekStart.AddDays(i), slot, recipe?.Id, recipe?.Name);
        }).ToList();

        return new Proposal(weekStart, days, dish1, dish2, bread,
            [.. ranked.Where(r => r != dish1 && r != dish2).Take(MaxAlternatives)], relaxed);
    }

    private static List<RecipeCatalog.Card> Rank(IEnumerable<RecipeCatalog.Card> dishes) =>
        [.. dishes
            .OrderByDescending(r => r.Saving)
            .ThenBy(r => r.LastEaten ?? DateOnly.MinValue)
            .ThenBy(r => r.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("da-DK"), true))];

    private static bool SharesMain(RecipeCatalog.Card dish, RecipeCatalog.Card? other) =>
        other is not null && dish.MainKeys.Intersect(other.MainKeys).Any();
}
