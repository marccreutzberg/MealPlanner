using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Meals;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.MealPlans;

/// <summary>
/// The household's basics ("har vi altid"): recipe lines for them start unticked when dishes go in the basket.
/// GET /api/pantry, PUT /api/pantry (add one), DELETE /api/pantry?name=, and the matching MCP tools.
/// </summary>
public static class ManagePantry
{
    public sealed record Body(string Name);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/pantry", async (ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
            TypedResults.Ok(await handler.ListAsync(user.GetHouseholdId(), ct)));

        app.MapPut("/api/pantry", async Task<Results<Ok<List<string>>, ProblemHttpResult>> (Body body, ClaimsPrincipal user,
            Handler handler, CancellationToken ct) =>
        {
            var result = await handler.AddAsync(user.GetHouseholdId(), body.Name ?? "", ct);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : TypedResults.Problem(result.Error!.Message, statusCode: StatusCodes.Status400BadRequest);
        });

        app.MapDelete("/api/pantry", async Task<Results<Ok<List<string>>, NotFound>> (string name, ClaimsPrincipal user,
            Handler handler, CancellationToken ct) =>
        {
            var result = await handler.RemoveAsync(user.GetHouseholdId(), name, ct);
            return result.IsSuccess ? TypedResults.Ok(result.Value!) : TypedResults.NotFound();
        });
    }

    public sealed class Handler(AppDbContext db)
    {
        public Task<List<string>> ListAsync(int householdId, CancellationToken ct) => LoadNamesAsync(db, householdId, ct);

        /// <summary>Adds a basic; one that is already there is left as it is. Returns all basics.</summary>
        public async Task<Result<List<string>>> AddAsync(int householdId, string name, CancellationToken ct)
        {
            name = name.Trim();
            if (Pantry.Key(name).Length == 0 || name.Length > 100) return Error.Invalid("name is required (max 100 characters)");
            if (await FindAsync(db, householdId, name, ct) is null)
            {
                db.PantryItems.Add(new PantryItem { HouseholdId = householdId, Name = char.ToUpperInvariant(name[0]) + name[1..] });
                await db.SaveChangesAsync(ct);
            }
            return await LoadNamesAsync(db, householdId, ct);
        }

        /// <summary>Removes a basic; returns the ones left.</summary>
        public async Task<Result<List<string>>> RemoveAsync(int householdId, string name, CancellationToken ct)
        {
            var item = await FindAsync(db, householdId, name, ct);
            if (item is null) return Error.NotFound($"'{name}' is not one of the basics");
            db.PantryItems.Remove(item);
            await db.SaveChangesAsync(ct);
            return await LoadNamesAsync(db, householdId, ct);
        }
    }

    public static async Task<List<string>> LoadNamesAsync(AppDbContext db, int householdId, CancellationToken ct) =>
        await db.PantryItems.Where(p => p.HouseholdId == householdId).OrderBy(p => p.Name).Select(p => p.Name).ToListAsync(ct);

    public static async Task<Pantry> LoadAsync(AppDbContext db, int householdId, CancellationToken ct) =>
        new(await LoadNamesAsync(db, householdId, ct));

    /// <summary>Names are compared as keys, so "Olie" and "olie" are the same basic.</summary>
    private static async Task<PantryItem?> FindAsync(AppDbContext db, int householdId, string name, CancellationToken ct)
    {
        var key = Pantry.Key(name);
        var items = await db.PantryItems.Where(p => p.HouseholdId == householdId).ToListAsync(ct);
        return items.FirstOrDefault(p => Pantry.Key(p.Name) == key);
    }
}
