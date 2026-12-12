using System.Security.Claims;
using Hangfire;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Common.Search;
using MealPlanner.Api.Common.Trips;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.LocalOffers;

/// <summary>
/// Adds a local offer in one or more stores, one offer per store. Used by POST /api/local-offers and add_local_offer.
/// An earlier offer on the same ingredient in the same store is ended: the new price replaces it.
/// </summary>
public static class AddLocalOffer
{
    private const int MaxBuyCount = 24;

    /// <param name="Stores">Parts of chain names, e.g. ["rema", "løvbjerg", "kvickly"].</param>
    /// <param name="Ingredient">An existing ingredient's name; the offer is tied to it.</param>
    /// <param name="Heading">As shown in the store; defaults to the ingredient's name.</param>
    /// <param name="ValidFrom">First day; defaults to today.</param>
    /// <param name="ValidTo">Last day; null means the offer runs until it is ended.</param>
    /// <param name="IsPermanent">Never stale. Null: each store keeps the setting of the offer it replaces there.</param>
    public sealed record Command(
        List<string> Stores, string Ingredient, decimal Price, string? Heading = null, int BuyCount = 1,
        decimal? PrePrice = null, DateOnly? ValidFrom = null, DateOnly? ValidTo = null, string? Note = null,
        bool? IsPermanent = null);

    public sealed record Response(List<LocalOfferDto> Added, List<LocalOfferDto> Ended);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/api/local-offers", async (Command command, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
                (await handler.HandleAsync(command, user.GetHouseholdId(), ct)).ToHttpResult())
            .RequireAuthorization();

    public sealed class Handler(AppDbContext db, IBackgroundJobClient jobs, TimeProvider clock)
    {
        public async Task<Result<Response>> HandleAsync(Command command, int householdId, CancellationToken ct)
        {
            var today = DanishTime.Today(clock);
            var validFrom = command.ValidFrom ?? today;
            if (Validate(command, validFrom, today) is { } invalid) return invalid;

            var storeIds = await StoreNames.ResolveAsync(db, householdId, command.Stores, ct);
            if (!storeIds.IsSuccess) return storeIds.Error!;
            var stores = storeIds.Value!.Distinct().ToList();

            var ingredient = await ResolveIngredientAsync(command.Ingredient.Trim(), householdId, ct);
            if (!ingredient.IsSuccess) return ingredient.Error!;
            var ingredientId = ingredient.Value!.Id;

            var now = clock.GetUtcNow();
            var replaced = await db.LocalOffers
                .Where(l => l.IngredientId == ingredientId && stores.Contains(l.StoreId) && l.EndedUtc == null)
                .ToListAsync(ct);
            foreach (var old in replaced) old.End(now);

            var heading = string.IsNullOrWhiteSpace(command.Heading) ? ingredient.Value.Name : command.Heading.Trim();
            var note = string.IsNullOrWhiteSpace(command.Note) ? null : command.Note.Trim();
            var added = stores.Select(storeId => new LocalOffer
            {
                StoreId = storeId, Heading = heading, IngredientId = ingredientId, Price = command.Price,
                BuyCount = command.BuyCount, PrePrice = command.PrePrice, ValidFrom = validFrom, ValidTo = command.ValidTo,
                CreatedUtc = now, LastConfirmedUtc = now, Note = note,
                IsPermanent = command.IsPermanent ?? replaced.Any(r => r.StoreId == storeId && r.IsPermanent),
            }).ToList();
            db.LocalOffers.AddRange(added);
            await db.SaveChangesAsync(ct);

            MaterializeLocalOffersJob.Enqueue(jobs);

            var ids = added.Concat(replaced).Select(l => l.Id).ToList();
            var loaded = await db.LocalOffers.Include(l => l.Store).Include(l => l.Ingredient)
                .Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
            return new Response(
                [.. added.Select(l => LocalOfferDto.From(loaded[l.Id], now))],
                [.. replaced.Select(l => LocalOfferDto.From(loaded[l.Id], now))]);
        }

        private static Error? Validate(Command command, DateOnly validFrom, DateOnly today)
        {
            if (command.Stores is not { Count: > 0 } || command.Stores.All(string.IsNullOrWhiteSpace))
                return Error.Invalid("Name at least one store");
            if (string.IsNullOrWhiteSpace(command.Ingredient)) return Error.Invalid("ingredient is required");
            if (command.Price <= 0) return Error.Invalid("price must be above 0");
            if (command.BuyCount is < 1 or > MaxBuyCount) return Error.Invalid($"buyCount must be between 1 and {MaxBuyCount}");
            if (command.PrePrice is <= 0) return Error.Invalid("prePrice must be above 0");
            if (command.ValidTo is { } to && to < validFrom) return Error.Invalid("validTo is before validFrom");
            if (command.ValidTo is { } last && last < today) return Error.Invalid("validTo has already passed");
            return null;
        }

        /// <summary>The household's or a shared ingredient with exactly this name; otherwise the closest names.</summary>
        private async Task<Result<Ingredient>> ResolveIngredientAsync(string name, int householdId, CancellationToken ct)
        {
            var known = await db.Ingredients
                .Where(i => i.HouseholdId == null || i.HouseholdId == householdId)
                .ToListAsync(ct);
            var ingredient = known.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            if (ingredient is not null) return ingredient;

            var suggestions = known
                .Select(i => (i.Name, Score: FuzzySearch.Score(name, i.Name)))
                .Where(s => s.Score > 0).OrderByDescending(s => s.Score).Take(5).Select(s => s.Name).ToList();
            return Error.Invalid($"Unknown ingredient '{name}'. " + (suggestions.Count > 0
                ? $"Did you mean: {string.Join(", ", suggestions)}? "
                : "") + "Use add_ingredient to create it first.");
        }
    }
}
