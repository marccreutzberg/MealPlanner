using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Realtime;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Common.Trips;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.ShoppingList;

/// <summary>
/// Deletes items, or clears all bought items. Items on a trip are frozen there first.
/// DELETE /api/shopping-list/items/{id}, POST /api/shopping-list/clear-bought, remove_from_shopping_list and clear_bought.
/// </summary>
public static class RemoveItems
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapDelete("/api/shopping-list/items/{id:int}", async Task<Results<NoContent, NotFound>> (int id,
            ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
            (await handler.RemoveAsync(user.GetHouseholdId(), [id], ct)).IsSuccess
                ? TypedResults.NoContent()
                : TypedResults.NotFound());

        app.MapPost("/api/shopping-list/clear-bought", async (ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
            TypedResults.Ok(new { Deleted = await handler.ClearBoughtAsync(user.GetHouseholdId(), ct) }));
    }

    public sealed class Handler(AppDbContext db, ListNotifier notifier)
    {
        /// <summary>Deletes the household's items among <paramref name="itemIds"/>; returns how many.</summary>
        public async Task<Result<int>> RemoveAsync(int householdId, IReadOnlyCollection<int> itemIds, CancellationToken ct)
        {
            var ids = await db.ShoppingListItems
                .Where(i => itemIds.Contains(i.Id) && i.ShoppingList.HouseholdId == householdId)
                .Select(i => i.Id).ToListAsync(ct);
            if (ids.Count == 0) return Error.NotFound("None of the items are on the shopping list");
            return await DeleteAsync(householdId, ids, ct);
        }

        /// <summary>Deletes every bought item on the active list; returns how many.</summary>
        public async Task<int> ClearBoughtAsync(int householdId, CancellationToken ct)
        {
            // The ids are read once: an item ticked on the other phone meanwhile is left for next time.
            var ids = await db.ShoppingListItems
                .Where(i => i.IsBought && i.ShoppingList.HouseholdId == householdId && i.ShoppingList.IsActive)
                .Select(i => i.Id).ToListAsync(ct);
            return await DeleteAsync(householdId, ids, ct);
        }

        private async Task<int> DeleteAsync(int householdId, List<int> ids, CancellationToken ct)
        {
            await TripFreezer.FreezeAsync(db, ids, ct);
            var deleted = await db.ShoppingListItems.Where(i => ids.Contains(i.Id)).ExecuteDeleteAsync(ct);
            await notifier.ListChangedAsync(householdId, ct);
            return deleted;
        }
    }
}
