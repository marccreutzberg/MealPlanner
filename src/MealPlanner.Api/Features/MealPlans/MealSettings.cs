using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Matching;
using MealPlanner.Api.Common.Meals;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.MealPlans;

/// <summary>
/// The household's meal rhythm: the week template, how long before a dish may come again, and what the rye bread day
/// buys. GET and PUT /api/meal-settings.
/// </summary>
public static class MealSettings
{
    public const string BreadDayName = "Rugbrødsdag";

    private static readonly string[] DefaultBreadDay = ["Rugbrød", "Pålæg", "Leverpostej"];

    public sealed record Line(string Text, string? Quantity = null);

    public sealed record Dto(string Template, int RepeatAfterDays, int BreadDayRecipeId, List<Line> BreadDay);

    public sealed record Body(string? Template = null, int? RepeatAfterDays = null, List<Line>? BreadDay = null);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/meal-settings", async (ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
            TypedResults.Ok(await handler.GetAsync(user.GetHouseholdId(), ct)));

        app.MapPut("/api/meal-settings", async (Body body, ClaimsPrincipal user, Handler handler, CancellationToken ct) =>
            (await handler.SaveAsync(body, user.GetHouseholdId(), ct)).ToHttpResult());
    }

    public sealed class Handler(AppDbContext db)
    {
        public async Task<Dto> GetAsync(int householdId, CancellationToken ct)
        {
            var household = await db.Households.SingleAsync(h => h.Id == householdId, ct);
            var bread = await EnsureBreadDayAsync(db, householdId, ct);
            return ToDto(household, bread);
        }

        public async Task<Result<Dto>> SaveAsync(Body body, int householdId, CancellationToken ct)
        {
            if (body.Template is not null && !WeekTemplate.IsValid(body.Template))
                return Error.Invalid("template is seven characters, Monday to Sunday: B (rugbrød), 1, 2 or - (nothing)");
            if (body.RepeatAfterDays is < 0 or > 365) return Error.Invalid("repeatAfterDays must be between 0 and 365");
            var lines = body.BreadDay?.Where(l => !string.IsNullOrWhiteSpace(l.Text)).ToList();
            if (lines is { Count: 0 }) return Error.Invalid("The rye bread day needs at least one item");
            if (lines?.Any(l => l.Text.Trim().Length > 300) == true) return Error.Invalid("Item text is max 300 characters");

            var household = await db.Households.SingleAsync(h => h.Id == householdId, ct);
            if (body.Template is not null) household.MealWeekTemplate = body.Template;
            if (body.RepeatAfterDays is { } days) household.RepeatAfterDays = days;

            var bread = await EnsureBreadDayAsync(db, householdId, ct);
            if (lines is not null)
            {
                var matcher = await IngredientMatcher.LoadAsync(db, householdId, ct);
                bread.Update(bread.Name, bread.Servings, bread.TotalMinutes, bread.IsChildFriendly, bread.Method,
                    lines.Select(l => NewLine(matcher, l.Text, l.Quantity)));
            }
            await db.SaveChangesAsync(ct);
            return ToDto(household, bread);
        }

        private static Dto ToDto(Household household, Recipe bread) =>
            new(household.MealWeekTemplate, household.RepeatAfterDays, bread.Id,
                [.. bread.Ingredients.Select(i => new Line(i.Text, i.Quantity))]);
    }

    /// <summary>
    /// The household's rye bread day recipe, created with a few usual items the first time. A recipe already named
    /// "Rugbrødsdag" becomes it.
    /// </summary>
    public static async Task<Recipe> EnsureBreadDayAsync(AppDbContext db, int householdId, CancellationToken ct)
    {
        var bread = await db.Recipes.Include(r => r.Ingredients)
            .FirstOrDefaultAsync(r => r.HouseholdId == householdId && (r.IsBreadDay || r.Name == BreadDayName), ct);
        if (bread is null)
        {
            var matcher = await IngredientMatcher.LoadAsync(db, householdId, ct);
            bread = new Recipe
            {
                HouseholdId = householdId, Name = BreadDayName, Servings = 4, TotalMinutes = 5, IsChildFriendly = true,
                Ingredients = [.. DefaultBreadDay.Select(t => NewLine(matcher, t, null))],
            };
            db.Recipes.Add(bread);
        }
        if (!bread.IsBreadDay || bread.Id == 0)
        {
            bread.IsBreadDay = true;
            await db.SaveChangesAsync(ct);
        }
        return bread;
    }

    private static RecipeIngredient NewLine(IngredientMatcher matcher, string text, string? quantity) => new()
    {
        Text = text.Trim(),
        Quantity = string.IsNullOrWhiteSpace(quantity) ? null : quantity.Trim(),
        IsMain = true,
        IngredientId = matcher.Match(text).Cast<int?>().FirstOrDefault(),
    };
}
