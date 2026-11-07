namespace MealPlanner.Api.Common.Meals;

/// <summary>
/// The household's usual week, Monday to Sunday: which days have dish 1, dish 2, the rye bread day or nothing.
/// Stored as seven characters ("B121--2": rugbrød mandag, ret 1 tirsdag og torsdag, ret 2 onsdag og søndag). Only a
/// starting point: "foreslå ugen" fills it, and each week can be changed by hand.
/// </summary>
public static class WeekTemplate
{
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<Slot>))]
    public enum Slot { None, BreadDay, Dish1, Dish2 }

    public const string Default = "B121--2";

    private static readonly Dictionary<char, Slot> Codes = new()
    {
        ['-'] = Slot.None, ['B'] = Slot.BreadDay, ['1'] = Slot.Dish1, ['2'] = Slot.Dish2,
    };

    public static bool IsValid(string? template) => template is { Length: 7 } && template.All(Codes.ContainsKey);

    /// <summary>The seven slots; an invalid template falls back to <see cref="Default"/>.</summary>
    public static Slot[] Parse(string? template) =>
        [.. (IsValid(template) ? template! : Default).Select(c => Codes[c])];

    public static string Format(IEnumerable<Slot> slots) =>
        new([.. slots.Select(s => Codes.First(c => c.Value == s).Key)]);
}
