using Hangfire;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.LocalOffers;

/// <summary>
/// Keeps one <see cref="Offer"/> row per active <see cref="LocalOffer"/>, so local prices are searched, put on the
/// shopping list and weighed in store selection like catalogue offers. Rows are updated in place (lists and trips
/// keep pointing at them) and deleted when the local offer has ended or passed its last day. Running offers get the
/// next seven days every time the job runs. Only rows from <see cref="OfferSource.Local"/> are touched.
/// </summary>
/// <remarks>Runs after every Tjek fetch, when a local offer is added or ended, and every night.</remarks>
public sealed class MaterializeLocalOffersJob(AppDbContext db, TimeProvider clock, ILogger<MaterializeLocalOffersJob> logger)
{
    public sealed record Result(int Published, int Removed);

    public static void Schedule(IRecurringJobManager jobs) =>
        // Rolls running offers forward at the start of the day, also when the Tjek fetch fails.
        jobs.AddOrUpdate<MaterializeLocalOffersJob>("publish-local-offers-daily", j => j.RunAsync(CancellationToken.None),
            "15 0 * * *", new RecurringJobOptions { TimeZone = DanishTime.Zone });

    /// <summary>Queues a run, so a new or ended local offer shows up right away.</summary>
    public static void Enqueue(IBackgroundJobClient jobs) =>
        jobs.Enqueue<MaterializeLocalOffersJob>(j => j.RunAsync(CancellationToken.None));

    [DisableConcurrentExecution(timeoutInSeconds: 120)]
    [AutomaticRetry(Attempts = 2)]
    public async Task<Result> RunAsync(CancellationToken ct)
    {
        var today = DanishTime.Today(clock);
        var active = await db.LocalOffers
            .Where(l => l.EndedUtc == null && (l.ValidTo == null || l.ValidTo >= today))
            .ToListAsync(ct);
        var rows = await db.Offers
            .Where(o => o.Source == OfferSource.Local)
            .Include(o => o.Ingredients)
            .ToListAsync(ct);

        var unused = rows.ToList();
        foreach (var local in active)
        {
            var row = rows.FirstOrDefault(o => o.LocalOfferId == local.Id);
            if (row is null)
            {
                row = new Offer();
                db.Offers.Add(row);
            }
            else
            {
                unused.Remove(row);
            }
            row.PublishLocal(local, today);
        }

        // Shopping list items that pointed at a removed row lose the link (ON DELETE SET NULL), not the item.
        db.Offers.RemoveRange(unused);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Local offers published: {Published} active, {Removed} rows removed", active.Count, unused.Count);
        return new Result(active.Count, unused.Count);
    }
}
