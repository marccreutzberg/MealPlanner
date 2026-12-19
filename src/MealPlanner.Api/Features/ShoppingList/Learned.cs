using System.Security.Claims;
using System.Text.Json.Serialization;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Common.Results;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.ShoppingList;

/// <summary>
/// What the app has learned for the household, and forgetting it: categories ("bleer" → Personlig pleje, when an item
/// was moved), standing stores ("bleer" → Netto) and remembered brands ("rugbrød" → Schulstad). Shared rules are not
/// the household's to forget. GET /api/learned, DELETE /api/learned?kind=&amp;name=, list_learned and forget_learned.
/// </summary>
public static class Learned
{
    [JsonConverter(typeof(JsonStringEnumConverter<Kind>))]
    public enum Kind
    {
        Category,
        Store,
        Variant,
    }

    public sealed record CategoryDto(string Term, string Category);

    public sealed record StoreDto(string ItemName, string Store);

    public sealed record VariantDto(string ItemName, string Variant);

    public sealed record Response(List<CategoryDto> Categories, List<StoreDto> Stores, List<VariantDto> Variants);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/learned", async (ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
            TypedResults.Ok(await handler.ListAsync(user.GetHouseholdId(), ct)));

        app.MapDelete("/api/learned", async (string kind, string name, ClaimsPrincipal user, Handler handler,
            CancellationToken ct) => TryParseKind(kind, out var k)
                ? (await handler.ForgetAsync(user.GetHouseholdId(), k, name, ct)).ToHttpResult()
                : ((Result<bool>)Error.Invalid("kind must be category, store or variant")).ToHttpResult());
    }

    /// <summary>Reads a kind by name in any case; numbers are refused.</summary>
    public static bool TryParseKind(string text, out Kind kind) =>
        Enum.TryParse(text, ignoreCase: true, out kind) && Enum.IsDefined(kind) && !char.IsDigit(text.TrimStart()[0]);

    public sealed class Handler(AppDbContext db)
    {
        public async Task<Response> ListAsync(int householdId, CancellationToken ct) => new(
            await db.CategoryRules.Where(r => r.HouseholdId == householdId).OrderBy(r => r.Term)
                .Select(r => new CategoryDto(r.Term, r.Category.Name)).ToListAsync(ct),
            await db.ItemStorePreferences.Where(p => p.HouseholdId == householdId).OrderBy(p => p.ItemName)
                .Select(p => new StoreDto(p.ItemName, p.Store.Name)).ToListAsync(ct),
            await db.ItemVariantPreferences.Where(p => p.HouseholdId == householdId).OrderBy(p => p.ItemName)
                .Select(p => new VariantDto(p.ItemName, p.Variant)).ToListAsync(ct));

        /// <summary>Forgets one learned thing by its (normalized) name.</summary>
        public async Task<Result<bool>> ForgetAsync(int householdId, Kind kind, string name, CancellationToken ct)
        {
            var key = IngredientMatcher.Normalize(name);
            var deleted = kind switch
            {
                Kind.Category => await db.CategoryRules.Where(r => r.HouseholdId == householdId && r.Term == key).ExecuteDeleteAsync(ct),
                Kind.Store => await db.ItemStorePreferences.Where(p => p.HouseholdId == householdId && p.ItemName == key).ExecuteDeleteAsync(ct),
                Kind.Variant => await db.ItemVariantPreferences.Where(p => p.HouseholdId == householdId && p.ItemName == key).ExecuteDeleteAsync(ct),
                _ => 0,
            };
            return deleted > 0 ? true : Error.NotFound($"Nothing learned for '{name}' ({kind})");
        }
    }
}
