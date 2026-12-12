using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Results;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.LocalOffers;

/// <summary>
/// Changes a local offer in place without ending it: whether it is permanent (never stale) and its note. A new price
/// goes through <see cref="AddLocalOffer"/>, which ends the old offer. Used by PATCH /api/local-offers/{id} and
/// update_local_offer.
/// </summary>
public static class UpdateLocalOffer
{
    /// <param name="IsPermanent">Null leaves it as it is.</param>
    /// <param name="Note">Null leaves it as it is; an empty text removes it.</param>
    public sealed record Command(int Id, bool? IsPermanent = null, string? Note = null);

    public sealed record Body(bool? IsPermanent = null, string? Note = null);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPatch("/api/local-offers/{id:int}", async (int id, Body body, Handler handler, CancellationToken ct) =>
                (await handler.HandleAsync(new Command(id, body.IsPermanent, body.Note), ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db, TimeProvider clock)
    {
        public async Task<Result<LocalOfferDto>> HandleAsync(Command command, CancellationToken ct)
        {
            var offer = await db.LocalOffers.Include(l => l.Store).Include(l => l.Ingredient)
                .SingleOrDefaultAsync(l => l.Id == command.Id, ct);
            if (offer is null) return Error.NotFound($"Local offer {command.Id} does not exist");
            if (offer.IsEnded) return Error.Invalid($"Local offer {command.Id} has ended; add it again instead");

            if (command.IsPermanent is { } permanent) offer.IsPermanent = permanent;
            if (command.Note is { } note) offer.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
            await db.SaveChangesAsync(ct);
            return LocalOfferDto.From(offer, clock.GetUtcNow());
        }
    }
}
