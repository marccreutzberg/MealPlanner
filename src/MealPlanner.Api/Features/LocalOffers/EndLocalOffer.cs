using Hangfire;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Results;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.LocalOffers;

/// <summary>
/// Ends a local offer: it leaves search, the shopping list and store selection. The row stays for history. Used by
/// POST /api/local-offers/{id}/end and end_local_offer. Ending an ended offer changes nothing.
/// </summary>
public static class EndLocalOffer
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/api/local-offers/{id:int}/end", async (int id, Handler handler, CancellationToken ct) =>
                (await handler.HandleAsync(id, ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db, IBackgroundJobClient jobs, TimeProvider clock)
    {
        public async Task<Result<LocalOfferDto>> HandleAsync(int id, CancellationToken ct)
        {
            var offer = await db.LocalOffers.Include(l => l.Store).Include(l => l.Ingredient)
                .SingleOrDefaultAsync(l => l.Id == id, ct);
            if (offer is null) return Error.NotFound($"Local offer {id} does not exist");

            var now = clock.GetUtcNow();
            if (offer.End(now))
            {
                await db.SaveChangesAsync(ct);
                MaterializeLocalOffersJob.Enqueue(jobs);
            }
            return LocalOfferDto.From(offer, now);
        }
    }
}
