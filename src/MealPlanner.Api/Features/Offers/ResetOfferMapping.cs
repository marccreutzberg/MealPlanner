using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.Offers;

/// <summary>
/// Undoes a mapping made by hand (map_offer): the matcher chooses the offer's ingredients again, also after the next
/// fetch. Local offers keep their fixed ingredient. DELETE /api/offers/{id}/mapping and reset_offer_mapping.
/// </summary>
public static class ResetOfferMapping
{
    public sealed record Response(int OfferId, string Heading, List<string> Ingredients);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapDelete("/api/offers/{id:int}/mapping", async (int id, Handler handler, CancellationToken ct) =>
                (await handler.HandleAsync(id, ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db)
    {
        public async Task<Result<Response>> HandleAsync(int offerId, CancellationToken ct)
        {
            var offer = await db.Offers.Include(o => o.Ingredients).SingleOrDefaultAsync(o => o.Id == offerId, ct);
            if (offer is null) return Error.NotFound($"Offer {offerId} does not exist");
            if (offer.Source == OfferSource.Local)
                return Error.Invalid($"Offer {offerId} is a local offer with a fixed ingredient. " +
                                     "End it and add a new local offer with the right ingredient instead.");

            // Offers are shared, so the shared dictionary decides, like the daily fetch.
            var matcher = await IngredientMatcher.LoadAsync(db, householdId: null, ct);
            offer.ResetToMatched(matcher.Match(offer.Heading, offer.Description));
            await db.SaveChangesAsync(ct);

            var ids = offer.Ingredients.Select(i => i.IngredientId).ToList();
            var names = await db.Ingredients.Where(i => ids.Contains(i.Id)).OrderBy(i => i.Name).Select(i => i.Name)
                .ToListAsync(ct);
            return new Response(offer.Id, offer.Heading, names);
        }
    }
}
