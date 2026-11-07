namespace MealPlanner.Api.Domain;

/// <summary>
/// The unit everything personal belongs to. Location and radius decide which offers are fetched.
/// </summary>
public class Household
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public int RadiusMeters { get; set; }

    /// <summary>A third store is only added to a trip when it saves more than this amount (DKK).</summary>
    public decimal ThirdStoreThreshold { get; set; }

    /// <summary>The usual week for "foreslå ugen", see <c>WeekTemplate</c> ("B121--2").</summary>
    public string MealWeekTemplate { get; set; } = "B121--2";

    /// <summary>A dish is not suggested again until this many days after it was last eaten.</summary>
    public int RepeatAfterDays { get; set; } = 21;

    public List<HouseholdStore> Stores { get; set; } = [];
}
