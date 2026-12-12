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
/// Merges a duplicate ingredient into another ("Skæreost" into "Skiveost"): its keywords and exclusions, recipe lines,
/// shopping list items, local offers and offer mappings move over, then it is deleted. A local offer is ended instead
/// of moved where the target already has an active one in that store. POST /api/ingredients/merge and merge_ingredient.
/// </summary>
public static class MergeIngredient
{
    public sealed record Command(string From, string Into);

    public sealed record Response(string Into, List<string> Keywords, List<string> Exclusions, List<string> OfferExclusions,
        int RecipeLinesMoved, int ListItemsMoved, int LocalOffersMoved, int LocalOffersEnded, int OffersRematched,
        int RecipeLinesLinked, List<string> Warnings);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/api/ingredients/merge", async (Command command, ClaimsPrincipal user, Handler handler,
                CancellationToken ct) => (await handler.HandleAsync(command, user.GetHouseholdId(), ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db, IBackgroundJobClient jobs, TimeProvider clock)
    {
        public async Task<Result<Response>> HandleAsync(Command c, int householdId, CancellationToken ct)
        {
            var fromResult = await IngredientChanges.FindAsync(db, c.From, householdId, ct);
            if (!fromResult.IsSuccess) return fromResult.Error!;
            var intoResult = await IngredientChanges.FindAsync(db, c.Into, householdId, ct);
            if (!intoResult.IsSuccess) return intoResult.Error!;
            var (from, into) = (fromResult.Value!, intoResult.Value!);
            if (from.Id == into.Id) return Error.Invalid($"Cannot merge '{from.Name}' into itself");

            foreach (var alias in from.Aliases)
                if (!into.Aliases.Any(a => a.Text == alias.Text && a.IsExclusion == alias.IsExclusion
                                           && a.AppliesToWholeOffer == alias.AppliesToWholeOffer))
                    into.Aliases.Add(new IngredientAlias
                    {
                        Text = alias.Text, IsExclusion = alias.IsExclusion, AppliesToWholeOffer = alias.AppliesToWholeOffer,
                        HouseholdId = alias.HouseholdId,
                    });
            db.IngredientAliases.RemoveRange(from.Aliases);

            var lines = await db.RecipeIngredients.Where(l => l.IngredientId == from.Id).ToListAsync(ct);
            foreach (var line in lines) line.IngredientId = into.Id;
            var items = await db.ShoppingListItems.Where(i => i.IngredientId == from.Id).ToListAsync(ct);
            foreach (var item in items) item.IngredientId = into.Id;

            var (moved, ended) = await MoveLocalOffersAsync(from.Id, into.Id, ct);

            var mappings = await db.OfferIngredients.Where(x => x.IngredientId == from.Id).ToListAsync(ct);
            var offerIds = mappings.Select(x => x.OfferId).ToList();
            var alreadyInto = await db.OfferIngredients
                .Where(x => x.IngredientId == into.Id && offerIds.Contains(x.OfferId))
                .Select(x => x.OfferId).ToListAsync(ct);
            db.OfferIngredients.RemoveRange(mappings);
            db.OfferIngredients.AddRange(offerIds.Except(alreadyInto)
                .Select(id => new OfferIngredient { OfferId = id, IngredientId = into.Id }));

            db.Ingredients.Remove(from);
            await db.SaveChangesAsync(ct);

            var (rematched, linked) = await IngredientChanges.AfterChangeAsync(db, householdId, ct);
            MaterializeLocalOffersJob.Enqueue(jobs);
            return new Response(into.Name, IngredientWords.Keywords(into.Aliases), IngredientWords.Exclusions(into.Aliases),
                IngredientWords.OfferExclusions(into.Aliases), lines.Count, items.Count, moved, ended, rematched, linked,
                [.. IngredientWords.Conflicts(into.Aliases).Select(IngredientWords.ConflictWarning)]);
        }

        /// <summary>Active local offers move unless the target has one in that store; ended ones move as history.</summary>
        private async Task<(int Moved, int Ended)> MoveLocalOffersAsync(int fromId, int intoId, CancellationToken ct)
        {
            var today = DanishTime.Today(clock);
            var now = clock.GetUtcNow();
            var targetStores = (await db.LocalOffers
                    .Where(l => l.IngredientId == intoId && l.EndedUtc == null)
                    .ToListAsync(ct))
                .Where(l => l.IsActiveOn(today)).Select(l => l.StoreId).ToHashSet();

            int moved = 0, ended = 0;
            foreach (var local in await db.LocalOffers.Where(l => l.IngredientId == fromId).ToListAsync(ct))
            {
                if (local.IsActiveOn(today) && targetStores.Contains(local.StoreId))
                {
                    local.End(now);
                    ended++;
                }
                else if (local.IsActiveOn(today))
                {
                    moved++;
                }
                local.IngredientId = intoId;
            }
            return (moved, ended);
        }
    }
}
