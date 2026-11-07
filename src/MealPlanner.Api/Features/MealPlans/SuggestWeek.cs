using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Meals;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.MealPlans;

/// <summary>
/// "Foreslå ugen": two dishes from the household's recipes laid out on the week template, plus the rye bread day,
/// with alternatives to swap in. Saves nothing; the plan is saved with PUT /api/meal-plans/{week}.
/// GET /api/meal-plans/{week}/suggestion and suggest_week.
/// </summary>
public static class SuggestWeek
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/meal-plans/{week}/suggestion", async (DateOnly week, ClaimsPrincipal user, Handler handler,
                CancellationToken ct) =>
            TypedResults.Ok(await handler.HandleAsync(week, user.GetHouseholdId(), ct)));

    public sealed class Handler(AppDbContext db, TimeProvider clock)
    {
        public async Task<WeekSuggester.Proposal> HandleAsync(DateOnly week, int householdId, CancellationToken ct)
        {
            var weekStart = MealPlan.MondayOf(week);
            var today = DanishTime.Today(clock);
            await MealSettings.EnsureBreadDayAsync(db, householdId, ct);
            var household = await db.Households.AsNoTracking().SingleAsync(h => h.Id == householdId, ct);

            // Offers from the week's Monday, or from today when the week has started.
            var from = weekStart > today ? weekStart : today;
            var recipes = await RecipeCatalog.LoadAsync(db, householdId, from, today, ct);
            return WeekSuggester.Suggest(WeekTemplate.Parse(household.MealWeekTemplate), weekStart, recipes, today,
                household.RepeatAfterDays);
        }
    }
}
