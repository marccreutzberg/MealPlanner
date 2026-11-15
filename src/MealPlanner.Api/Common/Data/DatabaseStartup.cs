using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Common.Data;

public static class DatabaseStartup
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    private const int MaxAttempts = 24;

    /// <summary>
    /// Applies pending migrations (which also runs the EF seeding hook) before anything else touches the database.
    /// Retries for about two minutes because the SQL container may still be starting.
    /// </summary>
    public static async Task MigrateDatabaseAsync(this WebApplication app, CancellationToken ct = default)
    {
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DatabaseStartup));

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = app.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
                await db.Database.MigrateAsync(ct);
                logger.LogInformation("Database migrated and seeded");
                if (pending.Any(m => m.EndsWith("_" + UnitPriceMigration, StringComparison.Ordinal)))
                    await BackfillUnitPricesAsync(db, logger, ct);
                return;
            }
            catch (SqlException ex) when (attempt < MaxAttempts)
            {
                logger.LogWarning("Database not ready (attempt {Attempt}/{Max}): {Message}", attempt, MaxAttempts, ex.Message);
                await Task.Delay(RetryDelay, ct);
            }
        }
    }

    private const string UnitPriceMigration = "OfferUnitPrice";

    /// <summary>
    /// Offers written before unit prices existed get theirs once, right after the migration that adds the columns,
    /// so they compare by price per kilo at once instead of after the next fetch.
    /// </summary>
    private static async Task BackfillUnitPricesAsync(AppDbContext db, ILogger logger, CancellationToken ct)
    {
        var offers = await db.Offers.ToListAsync(ct);
        foreach (var offer in offers) offer.SetUnitPrice();
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Unit prices worked out for {Count} offers, {Known} with a price per kilo or litre",
            offers.Count, offers.Count(o => o.UnitPrice is not null));
    }
}
