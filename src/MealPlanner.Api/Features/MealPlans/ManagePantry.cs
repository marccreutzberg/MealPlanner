using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Meals;
using MealPlanner.Api.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.MealPlans;

/// <summary>
/// The household's basics ("har vi altid"): recipe lines for them start unticked when dishes go in the basket.
/// GET /api/pantry, PUT /api/pantry (add one), DELETE /api/pantry?name=.
/// </summary>
public static class ManagePantry
{
    public sealed record Body(string Name);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/pantry", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            TypedResults.Ok(await LoadNamesAsync(db, user.GetHouseholdId(), ct)));

        app.MapPut("/api/pantry", async Task<Results<Ok<List<string>>, ProblemHttpResult>> (Body body, ClaimsPrincipal user,
            AppDbContext db, CancellationToken ct) =>
        {
            var name = body.Name?.Trim() ?? "";
            if (Pantry.Key(name).Length == 0 || name.Length > 100)
                return TypedResults.Problem("name is required (max 100 characters)", statusCode: StatusCodes.Status400BadRequest);
            var householdId = user.GetHouseholdId();
            if (await FindAsync(db, householdId, name, ct) is null)
            {
                db.PantryItems.Add(new PantryItem { HouseholdId = householdId, Name = char.ToUpperInvariant(name[0]) + name[1..] });
                await db.SaveChangesAsync(ct);
            }
            return TypedResults.Ok(await LoadNamesAsync(db, householdId, ct));
        });

        app.MapDelete("/api/pantry", async Task<Results<Ok<List<string>>, NotFound>> (string name, ClaimsPrincipal user,
            AppDbContext db, CancellationToken ct) =>
        {
            var householdId = user.GetHouseholdId();
            var item = await FindAsync(db, householdId, name, ct);
            if (item is null) return TypedResults.NotFound();
            db.PantryItems.Remove(item);
            await db.SaveChangesAsync(ct);
            return TypedResults.Ok(await LoadNamesAsync(db, householdId, ct));
        });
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
