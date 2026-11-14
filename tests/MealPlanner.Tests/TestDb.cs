using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MealPlanner.Tests;

/// <summary>
/// The app's model on an in-memory SQLite database, for tests of jobs and handlers that query.
/// SQLite cannot compare <see cref="DateTimeOffset"/>, so those are stored as sortable numbers.
/// </summary>
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection connection;

    public TestDb()
    {
        connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    /// <summary>A new context on the same database, like a new request or job scope.</summary>
    public AppDbContext NewContext() =>
        new SqliteAppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

    /// <summary>A household with all the given chains active, the first as home store.</summary>
    public (int HouseholdId, Dictionary<string, int> Stores) SeedHousehold(params string[] chains)
    {
        using var db = NewContext();
        var stores = chains.Select(c => new Store { Name = c, TjekDealerId = "dealer-" + c, Color = "#000" }).ToList();
        var household = new Household
        {
            Name = "Test", Latitude = 55.97, Longitude = 10.15, RadiusMeters = 20_000,
            Stores = [.. stores.Select((s, i) => new HouseholdStore { Store = s, IsHomeStore = i == 0 })],
        };
        db.Households.Add(household);
        db.SaveChanges();
        return (household.Id, stores.ToDictionary(s => s.Name, s => s.Id));
    }

    /// <summary>A shared ingredient whose name is also its keyword.</summary>
    public int SeedIngredient(string name)
    {
        using var db = NewContext();
        var category = db.Categories.FirstOrDefault() ?? new Category { Name = "Mejeri", Color = "#fff" };
        var ingredient = new Ingredient
        {
            Name = name, Category = category, Aliases = [new IngredientAlias { Text = name.ToLowerInvariant() }],
        };
        db.Ingredients.Add(ingredient);
        db.SaveChanges();
        return ingredient.Id;
    }

    public void Dispose() => connection.Dispose();

    private sealed class SqliteAppDbContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            base.ConfigureConventions(configurationBuilder);
            configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        }
    }
}

/// <summary>A clock the test moves by hand.</summary>
public sealed class TestClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;

    public override TimeZoneInfo LocalTimeZone => DanishTime.Zone;
}

/// <summary>Records the Hangfire jobs a handler queues instead of running them.</summary>
public sealed class TestJobClient : IBackgroundJobClient
{
    public List<Job> Created { get; } = [];

    public string Create(Job job, IState state)
    {
        Created.Add(job);
        return Created.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public bool ChangeState(string jobId, IState state, string expectedState) => true;

    public int Queued<T>() => Created.Count(j => j.Type == typeof(T));
}
