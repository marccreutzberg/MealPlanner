using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Lists;
using MealPlanner.Api.Common.Realtime;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.Staples;

/// <summary>
/// "Har nok" (snooze a suggestion without touching the rhythm) and "altid med" (pin or unpin an item).
/// POST /api/staples/snooze, GET/PUT/DELETE /api/staples/pinned, and the matching MCP tools.
/// </summary>
public static class ManageStaples
{
    public sealed record SnoozeBody(string Name);

    public sealed record PinBody(string Name, string? DefaultQuantity = null);

    public sealed record PinnedDto(int Id, string Name, string? DefaultQuantity);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/staples/snooze", async Task<Results<Ok<DateOnly>, ProblemHttpResult>> (SnoozeBody body,
            ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
        {
            var result = await handler.SnoozeAsync(user.GetHouseholdId(), body.Name ?? "", ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value)
                : TypedResults.Problem(result.Error!.Message, statusCode: StatusCodes.Status400BadRequest);
        });

        app.MapGet("/api/staples/pinned", async (ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
            TypedResults.Ok(await handler.ListPinnedAsync(user.GetHouseholdId(), ct)));

        app.MapPut("/api/staples/pinned", async Task<Results<Ok<PinnedDto>, ProblemHttpResult>> (PinBody body,
            ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
        {
            var result = await handler.PinAsync(user.GetHouseholdId(), body.Name ?? "", body.DefaultQuantity, ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : TypedResults.Problem(result.Error!.Message, statusCode: StatusCodes.Status400BadRequest);
        });

        app.MapDelete("/api/staples/pinned", async Task<Results<NoContent, NotFound>> (string name, ClaimsPrincipal user,
            Handler handler, CancellationToken ct) =>
            (await handler.UnpinAsync(user.GetHouseholdId(), name, ct)).IsSuccess
                ? TypedResults.NoContent()
                : TypedResults.NotFound());
    }

    public sealed class Handler(AppDbContext db, TimeProvider clock, ListNotifier notifier)
    {
        /// <summary>"Har nok": the suggestion stays away for a while; returns the day it may come back.</summary>
        public async Task<Result<DateOnly>> SnoozeAsync(int householdId, string name, CancellationToken ct)
        {
            var key = PurchaseRhythm.Key(name);
            if (key.Length == 0) return Error.Invalid("name is required");
            var today = DanishTime.Today(clock);

            var history = (await db.PurchaseHistory.Where(p => p.HouseholdId == householdId)
                    .Select(p => new { p.ItemName, p.Quantity, p.BoughtAt }).ToListAsync(ct))
                .Where(p => PurchaseRhythm.Key(p.ItemName) == key)
                .Select(p => new PurchaseRhythm.Purchase(p.ItemName, p.Quantity, DanishTime.ToDate(p.BoughtAt)))
                .ToList();
            var until = today.AddDays(PurchaseRhythm.SnoozeDays(PurchaseRhythm.Rhythm(history)));

            var snooze = await db.ItemSnoozes.FirstOrDefaultAsync(s => s.HouseholdId == householdId && s.ItemName == key, ct);
            if (snooze is null) db.ItemSnoozes.Add(new ItemSnooze { HouseholdId = householdId, ItemName = key, Until = until });
            else snooze.Until = until;
            await db.SaveChangesAsync(ct);
            await notifier.ListChangedAsync(householdId, ct);
            return until;
        }

        public async Task<List<PinnedDto>> ListPinnedAsync(int householdId, CancellationToken ct) =>
            await db.PinnedItems.Where(p => p.HouseholdId == householdId).OrderBy(p => p.ItemName)
                .Select(p => new PinnedDto(p.Id, p.ItemName, p.DefaultQuantity)).ToListAsync(ct);

        /// <summary>"Altid med": pins the item, or changes the usual amount of a pin with the same name.</summary>
        public async Task<Result<PinnedDto>> PinAsync(int householdId, string name, string? defaultQuantity,
            CancellationToken ct)
        {
            name = name.Trim();
            if (name.Length is 0 or > 200) return Error.Invalid("name is required (max 200 characters)");

            var pin = await FindPinnedAsync(householdId, name, ct);
            if (pin is null)
            {
                pin = new PinnedItem { HouseholdId = householdId, ItemName = name };
                db.PinnedItems.Add(pin);
            }
            pin.DefaultQuantity = string.IsNullOrWhiteSpace(defaultQuantity) ? null : defaultQuantity.Trim();
            await db.SaveChangesAsync(ct);
            await notifier.ListChangedAsync(householdId, ct);
            return new PinnedDto(pin.Id, pin.ItemName, pin.DefaultQuantity);
        }

        public async Task<Result<bool>> UnpinAsync(int householdId, string name, CancellationToken ct)
        {
            var pin = await FindPinnedAsync(householdId, name, ct);
            if (pin is null) return Error.NotFound($"'{name}' is not pinned");
            db.PinnedItems.Remove(pin);
            await db.SaveChangesAsync(ct);
            await notifier.ListChangedAsync(householdId, ct);
            return true;
        }

        /// <summary>Pinned names are compared normalised, so "Mælk" and "mælk" are the same pin.</summary>
        private async Task<PinnedItem?> FindPinnedAsync(int householdId, string name, CancellationToken ct)
        {
            var key = PurchaseRhythm.Key(name);
            var pins = await db.PinnedItems.Where(p => p.HouseholdId == householdId).ToListAsync(ct);
            return pins.FirstOrDefault(p => PurchaseRhythm.Key(p.ItemName) == key);
        }
    }
}
