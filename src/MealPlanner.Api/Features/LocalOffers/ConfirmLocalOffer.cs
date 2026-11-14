using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Results;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.LocalOffers;

/// <summary>
/// Records that the price is still in the store, so the offer is no longer stale. Used by
/// POST /api/local-offers/{id}/confirm and confirm_local_offer.
/// </summary>
public static class ConfirmLocalOffer
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/api/local-offers/{id:int}/confirm", async (int id, Handler handler, CancellationToken ct) =>
                (await handler.HandleAsync(id, ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db, TimeProvider clock)
    {
        public async Task<Result<LocalOfferDto>> HandleAsync(int id, CancellationToken ct)
        {
            var offer = await db.LocalOffers.Include(l => l.Store).Include(l => l.Ingredient)
                .SingleOrDefaultAsync(l => l.Id == id, ct);
            if (offer is null) return Error.NotFound($"Local offer {id} does not exist");
            if (offer.IsEnded) return Error.Invalid($"Local offer {id} has ended; add it again instead");

            var now = clock.GetUtcNow();
            offer.Confirm(now);
            await db.SaveChangesAsync(ct);
            return LocalOfferDto.From(offer, now);
        }
    }
}
