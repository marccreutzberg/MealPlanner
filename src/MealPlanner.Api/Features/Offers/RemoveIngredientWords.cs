using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;

namespace MealPlanner.Api.Features.Offers;

/// <summary>
/// Removes keywords and exclusions from an ingredient (add_ingredient can only add), e.g. "kaffekapsler" that ended up
/// both a keyword and an exclusion on Kaffe. Afterwards offers and recipe lines are matched again.
/// POST /api/ingredients/remove-words and remove_ingredient_words.
/// </summary>
public static class RemoveIngredientWords
{
    public sealed record Command(string Name, List<string>? Keywords = null, List<string>? Exclusions = null,
        List<string>? OfferExclusions = null);

    /// <param name="NotFound">Words given that the ingredient did not have, as given.</param>
    public sealed record Response(string Name, List<string> Keywords, List<string> Exclusions, List<string> OfferExclusions,
        List<string> NotFound, int OffersRematched, int RecipeLinesLinked);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/api/ingredients/remove-words", async (Command command, ClaimsPrincipal user, Handler handler,
                CancellationToken ct) => (await handler.HandleAsync(command, user.GetHouseholdId(), ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db)
    {
        public async Task<Result<Response>> HandleAsync(Command c, int householdId, CancellationToken ct)
        {
            var found = await IngredientChanges.FindAsync(db, c.Name, householdId, ct);
            if (!found.IsSuccess) return found.Error!;
            var ingredient = found.Value!;

            var notFound = new List<string>();
            var remove = new List<IngredientAlias>();
            void Pick(List<string>? words, Func<IngredientAlias, bool> kind)
            {
                foreach (var word in words ?? [])
                {
                    var text = IngredientMatcher.Normalize(word);
                    var aliases = ingredient.Aliases.Where(a => kind(a) && a.Text == text).ToList();
                    if (aliases.Count == 0) notFound.Add(word);
                    remove.AddRange(aliases);
                }
            }
            Pick(c.Keywords, a => !a.IsExclusion);
            Pick(c.Exclusions, a => a.IsExclusion && !a.AppliesToWholeOffer);
            Pick(c.OfferExclusions, a => a.IsExclusion && a.AppliesToWholeOffer);

            if (ingredient.Aliases.Where(a => !a.IsExclusion).All(remove.Contains))
                return Error.Invalid($"Cannot remove the last keyword of '{ingredient.Name}': it would match nothing");

            foreach (var alias in remove.Distinct())
            {
                ingredient.Aliases.Remove(alias);
                db.IngredientAliases.Remove(alias);
            }
            await db.SaveChangesAsync(ct);

            var (rematched, linked) = remove.Count > 0 ? await IngredientChanges.AfterChangeAsync(db, householdId, ct) : (0, 0);
            return new Response(ingredient.Name, IngredientWords.Keywords(ingredient.Aliases),
                IngredientWords.Exclusions(ingredient.Aliases), IngredientWords.OfferExclusions(ingredient.Aliases), notFound,
                rematched, linked);
        }
    }
}
