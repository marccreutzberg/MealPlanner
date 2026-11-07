using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.Offers;

/// <summary>
/// Adds an ingredient without going through an offer ("kogt skinke", "iceberg" when neither is on offer), or more
/// keywords and exclusions to one that exists. Afterwards offers and the household's recipe lines without an
/// ingredient are matched again, so a recipe saved before the ingredient existed finds it. Shared like the ingredients
/// map_offer creates. POST /api/ingredients and add_ingredient.
/// </summary>
public static class AddIngredient
{
    /// <param name="Keywords">Words that mean this ingredient in offer headings and recipes; the name is always one.</param>
    /// <param name="Exclusions">Words that rule it out ("skinke" for culotte that is not beef).</param>
    public sealed record Command(string Name, string Category, List<string>? Keywords = null, List<string>? Exclusions = null);

    public sealed record Response(string Name, string Category, bool Created, List<string> Keywords, List<string> Exclusions,
        int OffersRematched, int RecipeLinesLinked);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/api/ingredients", async (Command command, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                (await handler.HandleAsync(command, user.GetHouseholdId(), ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db)
    {
        public async Task<Result<Response>> HandleAsync(Command c, int householdId, CancellationToken ct)
        {
            var name = c.Name?.Trim() ?? "";
            if (name.Length is 0 or > 100) return Error.Invalid("name is required (max 100 characters)");
            var keywords = Words(c.Keywords).Append(IngredientMatcher.Normalize(name)).Distinct().ToList();
            var exclusions = Words(c.Exclusions).ToList();
            if (keywords.Concat(exclusions).Any(w => w.Length > 100)) return Error.Invalid("Keywords are max 100 characters");

            var category = await db.Categories.FirstOrDefaultAsync(x => x.Name == (c.Category ?? "").Trim(), ct);
            if (category is null)
            {
                var all = await db.Categories.OrderBy(x => x.SortOrder).Select(x => x.Name).ToListAsync(ct);
                return Error.Invalid($"Unknown category '{c.Category}'. Categories: {string.Join(", ", all)}");
            }

            var ingredient = (await db.Ingredients.Include(i => i.Aliases)
                    .Where(i => i.HouseholdId == null || i.HouseholdId == householdId).ToListAsync(ct))
                .FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            var created = ingredient is null;
            if (ingredient is null)
            {
                ingredient = new Ingredient { Name = char.ToUpperInvariant(name[0]) + name[1..], Category = category };
                db.Ingredients.Add(ingredient);
            }

            foreach (var (text, isExclusion) in keywords.Select(k => (k, false)).Concat(exclusions.Select(x => (x, true))))
                if (!ingredient.Aliases.Any(a => a.Text == text && a.IsExclusion == isExclusion))
                    ingredient.Aliases.Add(new IngredientAlias { Text = text, IsExclusion = isExclusion });
            await db.SaveChangesAsync(ct);

            var rematch = await OfferRematcher.RematchAllAsync(db, ct);
            var linked = await RecipeRelinker.RelinkAsync(db, householdId, ct);
            return new Response(ingredient.Name, category.Name, created,
                [.. ingredient.Aliases.Where(a => !a.IsExclusion).Select(a => a.Text)],
                [.. ingredient.Aliases.Where(a => a.IsExclusion).Select(a => a.Text)], rematch.Changed, linked);
        }

        private static IEnumerable<string> Words(List<string>? words) =>
            (words ?? []).Select(IngredientMatcher.Normalize).Where(w => w.Length > 0).Distinct();
    }
}
