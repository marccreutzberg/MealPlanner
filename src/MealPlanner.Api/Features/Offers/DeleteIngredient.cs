using System.Security.Claims;
using Hangfire;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.LocalOffers;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.Offers;

/// <summary>
/// Deletes an ingredient. Recipe lines and shopping list items keep their text but lose the link, offers lose the
/// ingredient, and local offers on it that ended or passed their last day go too. Refused while an active local offer
/// uses it. Afterwards offers and recipe lines are matched again, so a line may find another ingredient.
/// DELETE /api/ingredients and delete_ingredient.
/// </summary>
public static class DeleteIngredient
{
    public sealed record Command(string Name);

    public sealed record Response(string Name, int RecipeLinesUnlinked, int ListItemsUnlinked, int OffersUnmapped,
        int OffersRematched, int RecipeLinesLinked);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapDelete("/api/ingredients", async (string name, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                (await handler.HandleAsync(new Command(name), user.GetHouseholdId(), ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db, IBackgroundJobClient jobs, TimeProvider clock)
    {
        public async Task<Result<Response>> HandleAsync(Command c, int householdId, CancellationToken ct)
        {
            var found = await IngredientChanges.FindAsync(db, c.Name, householdId, ct);
            if (!found.IsSuccess) return found.Error!;
            var ingredient = found.Value!;

            var locals = await db.LocalOffers.Where(l => l.IngredientId == ingredient.Id).ToListAsync(ct);
            var today = DanishTime.Today(clock);
            if (locals.Any(l => l.IsActiveOn(today)))
                return Error.Invalid($"'{ingredient.Name}' has active local offers. End them with end_local_offer, or " +
                                     "use merge_ingredient to move them to another ingredient.");

            var lines = await db.RecipeIngredients.Where(l => l.IngredientId == ingredient.Id).ToListAsync(ct);
            foreach (var line in lines) line.IngredientId = null;
            var items = await db.ShoppingListItems.Where(i => i.IngredientId == ingredient.Id).ToListAsync(ct);
            foreach (var item in items) item.IngredientId = null;
            var mappings = await db.OfferIngredients.Where(x => x.IngredientId == ingredient.Id).ToListAsync(ct);
            db.OfferIngredients.RemoveRange(mappings);

            // Offer rows of ended local offers are already gone; the job removes any left behind.
            var localIds = locals.Select(l => l.Id).ToList();
            db.Offers.RemoveRange(await db.Offers.Where(o => o.LocalOfferId != null && localIds.Contains(o.LocalOfferId.Value))
                .ToListAsync(ct));
            db.LocalOffers.RemoveRange(locals);
            db.IngredientAliases.RemoveRange(ingredient.Aliases);
            db.Ingredients.Remove(ingredient);
            await db.SaveChangesAsync(ct);

            var (rematched, linked) = await IngredientChanges.AfterChangeAsync(db, householdId, ct);
            if (locals.Count > 0) MaterializeLocalOffersJob.Enqueue(jobs);
            return new Response(ingredient.Name, lines.Count, items.Count, mappings.Count, rematched, linked);
        }
    }
}
