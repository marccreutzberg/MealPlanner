using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Lists;
using MealPlanner.Api.Common.Meals;
using MealPlanner.Api.Common.Realtime;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Api.Features.MealPlans;

/// <summary>
/// "Læg i kurv" (spec 5.5): a week's dishes, or one dish, onto the shopping list through a checklist. The checklist
/// shows every ingredient line once with the amounts summed across dishes and days; basics start unticked and lines on
/// the list already are marked. Adding takes the chosen lines (or every ticked one), merges them into the list, and
/// gives a line used by one dish that dish as its trip group. Week days already added are skipped unless forced; a
/// dish added on its own counts as eaten today.
/// GET/POST /api/meal-plans/{week}/checklist|to-shopping-list and /api/recipes/{id}/checklist|to-shopping-list.
/// </summary>
public static class AddMealPlanToList
{
    public sealed record Body(bool Force = false, List<BasketChecklist.Choice>? Lines = null);

    public sealed record Checklist(DateOnly? WeekStart, int? RecipeId, List<string> Recipes, List<BasketChecklist.Line> Lines,
        int SkippedDays);

    public sealed record AddedLine(string Name, string? Quantity, List<string> Recipes);

    /// <param name="SkippedBasics">Basics left out because nothing chose them ("Salt", "Olie").</param>
    public sealed record Response(DateOnly? WeekStart, List<string> Recipes, List<AddedLine> Items, int SkippedDays,
        List<string> SkippedBasics);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/meal-plans/{week}/checklist", async (DateOnly week, bool? force, ClaimsPrincipal user,
                Handler handler, CancellationToken ct) =>
            (await handler.WeekChecklistAsync(week, force ?? false, user.GetHouseholdId(), ct)).ToHttpResult());

        app.MapPost("/api/meal-plans/{week}/to-shopping-list", async (DateOnly week, Body? body, ClaimsPrincipal user,
                Handler handler, CancellationToken ct) =>
            (await handler.HandleAsync(week, body?.Force ?? false, user.GetHouseholdId(), user.GetUserId(), ct, body?.Lines))
            .ToHttpResult());

        app.MapGet("/api/recipes/{id:int}/checklist", async (int id, ClaimsPrincipal user, Handler handler,
                CancellationToken ct) =>
            (await handler.RecipeChecklistAsync(id, user.GetHouseholdId(), ct)).ToHttpResult());

        app.MapPost("/api/recipes/{id:int}/to-shopping-list", async (int id, Body? body, ClaimsPrincipal user,
                Handler handler, CancellationToken ct) =>
            (await handler.AddRecipeAsync(id, body?.Lines, user.GetHouseholdId(), user.GetUserId(), ct)).ToHttpResult());
    }

    public sealed class Handler(AppDbContext db, ShoppingListWriter writer, ListNotifier notifier, TimeProvider clock)
    {
        public async Task<Result<Checklist>> WeekChecklistAsync(DateOnly week, bool force, int householdId, CancellationToken ct)
        {
            var loaded = await LoadWeekAsync(week, force, householdId, ct);
            if (!loaded.IsSuccess) return loaded.Error!;
            var (plan, entries) = loaded.Value!;
            var lines = await BuildAsync(entries.Select(e => e.Recipe), householdId, ct);
            return new Checklist(plan.WeekStart, null, [.. entries.Select(e => e.Recipe.Name).Distinct()], lines,
                plan.Entries.Count - entries.Count);
        }

        public async Task<Result<Checklist>> RecipeChecklistAsync(int recipeId, int householdId, CancellationToken ct)
        {
            var recipe = await LoadRecipeAsync(recipeId, householdId, ct);
            if (recipe is null) return Error.NotFound($"Recipe {recipeId} does not exist");
            return new Checklist(null, recipe.Id, [recipe.Name], await BuildAsync([recipe], householdId, ct), 0);
        }

        /// <param name="lines">The chosen lines; null adds every ticked line (everything but the basics).</param>
        public async Task<Result<Response>> HandleAsync(DateOnly week, bool force, int householdId, string userId,
            CancellationToken ct, List<BasketChecklist.Choice>? lines = null)
        {
            var loaded = await LoadWeekAsync(week, force, householdId, ct);
            if (!loaded.IsSuccess) return loaded.Error!;
            var (plan, entries) = loaded.Value!;

            var all = await BuildAsync(entries.Select(e => e.Recipe), householdId, ct);
            var added = await AddAsync(all, lines, householdId, userId, ct);
            if (!added.IsSuccess) return added.Error!;

            var now = clock.GetUtcNow();
            foreach (var entry in entries) entry.AddedToListAt = now;
            await db.SaveChangesAsync(ct);
            await notifier.ListChangedAsync(householdId, ct);
            return new Response(plan.WeekStart, [.. entries.Select(e => e.Recipe.Name).Distinct()], added.Value!.Items,
                plan.Entries.Count - entries.Count, added.Value.SkippedBasics);
        }

        public async Task<Result<Response>> AddRecipeAsync(int recipeId, List<BasketChecklist.Choice>? lines, int householdId,
            string userId, CancellationToken ct)
        {
            var recipe = await LoadRecipeAsync(recipeId, householdId, ct);
            if (recipe is null) return Error.NotFound($"Recipe {recipeId} does not exist");

            var added = await AddAsync(await BuildAsync([recipe], householdId, ct), lines, householdId, userId, ct);
            if (!added.IsSuccess) return added.Error!;

            if (!recipe.IsBreadDay) recipe.LastCookedOn = DanishTime.Today(clock);
            await db.SaveChangesAsync(ct);
            await notifier.ListChangedAsync(householdId, ct);
            return new Response(null, [recipe.Name], added.Value!.Items, 0, added.Value.SkippedBasics);
        }

        private async Task<Result<(MealPlan Plan, List<MealPlanEntry> Entries)>> LoadWeekAsync(DateOnly week, bool force,
            int householdId, CancellationToken ct)
        {
            var weekStart = MealPlan.MondayOf(week);
            var plan = await db.MealPlans.AsSplitQuery()
                .Include(p => p.Entries).ThenInclude(e => e.Recipe).ThenInclude(r => r.Ingredients)
                .FirstOrDefaultAsync(p => p.HouseholdId == householdId && p.WeekStart == weekStart, ct);
            if (plan is null || plan.Entries.Count == 0) return Error.NotFound($"No meal plan for the week of {weekStart:yyyy-MM-dd}");

            var entries = plan.EntriesForList(force);
            if (entries.Count == 0)
                return Error.Invalid("This week's dishes are already on the shopping list. Use force to add them again.");
            return (plan, entries);
        }

        private Task<Recipe?> LoadRecipeAsync(int recipeId, int householdId, CancellationToken ct) =>
            db.Recipes.Include(r => r.Ingredients).FirstOrDefaultAsync(r => r.Id == recipeId && r.HouseholdId == householdId, ct);

        /// <summary>The checklist for these dishes; a dish listed twice (two days) counts twice.</summary>
        private async Task<List<BasketChecklist.Line>> BuildAsync(IEnumerable<Recipe> dishes, int householdId, CancellationToken ct)
        {
            var recipes = dishes.ToList();
            var ids = recipes.SelectMany(r => r.Ingredients).Where(i => i.IngredientId != null)
                .Select(i => i.IngredientId!.Value).Distinct().ToList();
            var names = await db.Ingredients.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Name, ct);
            var list = await ShoppingListViews.GetActiveListAsync(db, householdId, ct);
            var open = await db.ShoppingListItems.Where(i => i.ShoppingListId == list.Id && !i.IsBought)
                .Select(i => new BasketChecklist.OpenItem(i.Name, i.Quantity)).ToListAsync(ct);
            var pantry = await ManagePantry.LoadAsync(db, householdId, ct);

            return BasketChecklist.Build(
                recipes.SelectMany(r => r.Ingredients.Select(i => new BasketChecklist.Source(r.Name, i.Text, i.Quantity,
                    i.IngredientId, i.IngredientId is { } id ? names.GetValueOrDefault(id) : null))),
                pantry, open);
        }

        private async Task<Result<(List<AddedLine> Items, List<string> SkippedBasics)>> AddAsync(List<BasketChecklist.Line> all,
            List<BasketChecklist.Choice>? choices, int householdId, string userId, CancellationToken ct)
        {
            var chosen = BasketChecklist.Choose(all, choices);
            var skippedBasics = all.Where(l => l.Basic is not null && !chosen.Any(c => c.Key == l.Key)).Select(l => l.Name).ToList();
            var items = chosen.Select(l => new AddedLine(l.Name, l.Quantity, l.Recipes)).ToList();
            if (items.Count == 0) return (items, skippedBasics);

            var written = await writer.AddAsync(
                [.. items.Select(l => new ShoppingListWriter.NewItem(l.Name, l.Quantity, Tag: l.Recipes.Count == 1 ? l.Recipes[0] : null))],
                householdId, userId, ct);
            if (!written.IsSuccess) return written.Error!;
            return (items, skippedBasics);
        }
    }
}
