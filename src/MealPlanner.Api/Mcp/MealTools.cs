using System.ComponentModel;
using System.Security.Claims;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Meals;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Features.MealPlans;
using MealPlanner.Api.Features.Recipes;
using MealPlanner.Api.Domain;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace MealPlanner.Api.Mcp;

/// <summary>MCP tools for recipes and meal plans (spec 5 and 6). Same handlers as the HTTP endpoints.</summary>
[McpServerToolType]
public sealed class MealTools(IHttpContextAccessor http)
{
    private ClaimsPrincipal User => (http.HttpContext ?? throw new McpException("No request context")).User;

    [McpServerTool(Name = "add_recipe", Title = "Save a recipe", Destructive = false, Idempotent = true)]
    [Description("Saves a dish for the household. Write recipes yourself (no copied methods from websites). Use Danish " +
                 "names and ingredient texts ('kyllingebryst', 'hakket oksekød 8-12%'), amounts as text ('500 g', '2 dl', " +
                 "'1 dåse'), and mark the main ingredients (meat, fish, the vegetables the dish is about) with isMain: " +
                 "suggest_meals scores dishes by them. Staples like salt and oil are not main. The method is short text. " +
                 "Saving a name that exists replaces that recipe; with recipeId exactly that recipe is replaced, its " +
                 "name too (use it to rename or fix a duplicate). Returns which lines matched a known ingredient. " +
                 "A dressing, sauce or side the household wants to keep but is not a dinner goes in with isSide: it is " +
                 "never suggested or put on a day, but can go on the list with add_to_basket.")]
    public async Task<AddRecipe.Response> AddRecipeAsync(
        AddRecipe.Handler handler,
        [Description("Dish name in Danish, e.g. 'Kylling i karry med ris'.")] string name,
        [Description("Number of servings the amounts are for.")] int servings,
        [Description("Total time in minutes.")] int totalMinutes,
        [Description("Suitable for children.")] bool isChildFriendly,
        [Description("Ingredient lines.")] List<AddRecipe.Line> ingredients,
        [Description("Short method.")] string? method = null,
        [Description("Tilbehør: a dressing, sauce or side, not a dinner.")] bool isSide = false,
        [Description("Id from get_recipes: replace exactly this recipe, also its name. Leave out to save by name.")]
        int? recipeId = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(new AddRecipe.Command(name, servings, totalMinutes, isChildFriendly, ingredients, method,
            isSide, recipeId), User.GetHouseholdId(), cancellationToken));

    [McpServerTool(Name = "get_recipe", Title = "Read a whole recipe", ReadOnly = true, Idempotent = true)]
    [Description("One of the household's recipes in full: every ingredient line with amount, whether it is a main " +
                 "ingredient and the ingredient it matched, plus the method. Give the id from get_recipes or the exact name.")]
    public async Task<RecipeViews.RecipeDto> GetRecipeAsync(
        GetRecipes.Handler handler,
        [Description("Recipe id from get_recipes.")] int? id = null,
        [Description("Exact recipe name in Danish, if no id.")] string? name = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.GetOneAsync(id, name, User.GetHouseholdId(), cancellationToken));

    [McpServerTool(Name = "delete_recipe", Title = "Delete a recipe", Destructive = true, Idempotent = true)]
    [Description("Deletes one of the household's recipes, e.g. a duplicate. It is taken off every meal plan day it is " +
                 "on (past days too, so it no longer counts as eaten); items already on the shopping list stay. Use " +
                 "get_recipes to find the id. To rename instead, save it again with add_recipe and recipeId.")]
    public async Task<DeleteRecipe.Response> DeleteRecipeAsync(
        DeleteRecipe.Handler handler,
        [Description("Recipe id from get_recipes.")] int id,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(id, User.GetHouseholdId(), cancellationToken));

    [McpServerTool(Name = "suggest_meals", Title = "Suggest meals from the offers", ReadOnly = true, Idempotent = true)]
    [Description("Ranks the household's own saved dishes by their estimated saving in kroner on the coming week's " +
                 "offers (basics like salt and oil left out), leaving out dishes eaten within the household's repeat " +
                 "window (21 days by default) and the rye bread day. Each suggestion shows when it was last eaten and the " +
                 "store and offer price per main ingredient. Prefer these over new dishes. Only if too few come back, look " +
                 "at search_offers for meat, fish and vegetables, write new dishes around them with add_recipe, and call " +
                 "this again.")]
    public async Task<SuggestMeals.Response> SuggestMealsAsync(
        SuggestMeals.Handler handler,
        [Description("How many dishes, 1-30.")] int count = 5,
        [Description("Only child-friendly dishes.")] bool? childFriendly = null,
        [Description("Max total minutes.")] int? maxMinutes = null,
        [Description("First day of the 7-day offer period (yyyy-MM-dd); default today.")] DateOnly? from = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(new SuggestMeals.Query(count, childFriendly, maxMinutes, from), User.GetHouseholdId(),
            cancellationToken));

    [McpServerTool(Name = "suggest_week", Title = "Suggest the week's meal plan", ReadOnly = true, Idempotent = true)]
    [Description("The household's usual week: two dishes that each come back on fixed days plus a rye bread day " +
                 "(e.g. rugbrød Monday, dish 1 Tuesday and Thursday, dish 2 Wednesday and Sunday). Picks the two dishes " +
                 "from their own recipes by saving on the offers, not eaten within the repeat window, with different main " +
                 "ingredients, and returns the days plus alternatives to swap in. Saves nothing: show it, let the user " +
                 "swap, then save with save_meal_plan. Use this first when asked for a meal plan.")]
    public Task<WeekSuggester.Proposal> SuggestWeekAsync(
        SuggestWeek.Handler handler,
        [Description("Any day in the week (yyyy-MM-dd).")] DateOnly week,
        CancellationToken cancellationToken = default) =>
        handler.HandleAsync(week, User.GetHouseholdId(), cancellationToken);

    [McpServerTool(Name = "get_recipes", Title = "The recipe collection", ReadOnly = true, Idempotent = true)]
    [Description("All the household's dishes with when each was last eaten, its next day on the meal plan and its " +
                 "estimated saving in kroner on the coming week's offers. The rye bread day is marked isBreadDay, " +
                 "dressings and sides (tilbehør, not dinners) isSide.")]
    public Task<List<RecipeCatalog.Card>> GetRecipesAsync(AppDbContext db, TimeProvider clock,
        CancellationToken cancellationToken = default)
    {
        var today = DanishTime.Today(clock);
        return RecipeCatalog.LoadAsync(db, User.GetHouseholdId(), today, today, cancellationToken);
    }

    [McpServerTool(Name = "get_basket_checklist", Title = "What would go on the list?", ReadOnly = true, Idempotent = true)]
    [Description("The checklist before dishes go on the shopping list: each ingredient once with amounts summed (a dish " +
                 "on two days counts twice), basics the household always has (salt, oil, flour) unticked, and lines " +
                 "already on the list marked. Give a week for its dishes not on the list yet, or a recipeId for one dish. " +
                 "Show it, ask what to change, then add with add_to_basket.")]
    public async Task<AddMealPlanToList.Checklist> GetBasketChecklistAsync(
        AddMealPlanToList.Handler handler,
        [Description("Any day in a meal plan week (yyyy-MM-dd).")] DateOnly? week = null,
        [Description("One dish instead of a week.")] int? recipeId = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(recipeId is { } id
            ? await handler.RecipeChecklistAsync(id, User.GetHouseholdId(), cancellationToken)
            : week is { } w ? await handler.WeekChecklistAsync(w, false, User.GetHouseholdId(), cancellationToken)
            : throw new McpException("Give a week or a recipeId"));

    [McpServerTool(Name = "add_to_basket", Title = "Put dishes on the shopping list", Destructive = false)]
    [Description("Puts a week's dishes (those not on the list yet) or one dish on the shopping list. Without lines it " +
                 "adds every ticked line of get_basket_checklist, i.e. everything but the basics; with lines only those " +
                 "keys, with an amount where the user changed it. A dish added on its own counts as eaten today.")]
    public async Task<AddMealPlanToList.Response> AddToBasketAsync(
        AddMealPlanToList.Handler handler,
        [Description("Any day in a meal plan week (yyyy-MM-dd).")] DateOnly? week = null,
        [Description("One dish instead of a week.")] int? recipeId = null,
        [Description("Checklist keys to add, optionally with a changed amount. Leave out for every ticked line.")]
        List<BasketChecklist.Choice>? lines = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(recipeId is { } id
            ? await handler.AddRecipeAsync(id, lines, User.GetHouseholdId(), User.GetUserId(), cancellationToken)
            : week is { } w ? await handler.HandleAsync(w, false, User.GetHouseholdId(), User.GetUserId(), cancellationToken, lines)
            : throw new McpException("Give a week or a recipeId"));

    [McpServerTool(Name = "save_meal_plan", Title = "Save the meal plan", Destructive = false, Idempotent = true)]
    [Description("Sets the dish for days in a Monday-to-Sunday week. Give recipes by id (from suggest_week or " +
                 "suggest_meals) or exact name. Only the given days change; a day with neither id nor name is cleared. " +
                 "Then offer to put the ingredients on the shopping list: show get_basket_checklist and add with " +
                 "add_to_basket.")]
    public async Task<MealPlanViews.MealPlanDto> SaveMealPlanAsync(
        SaveMealPlan.Handler handler,
        [Description("Any day in the week (yyyy-MM-dd).")] DateOnly week,
        [Description("Days to set: date plus recipeId or recipe name.")] List<SaveMealPlan.Day> days,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(new SaveMealPlan.Command(week, days), User.GetHouseholdId(), cancellationToken));

    [McpServerTool(Name = "get_meal_plan", Title = "Get the meal plan", ReadOnly = true, Idempotent = true)]
    [Description("The meal plan for the week containing a day: seven days with the dish (ingredients and method) and " +
                 "whether its ingredients are already on the shopping list.")]
    public Task<MealPlanViews.MealPlanDto> GetMealPlanAsync(
        GetMealPlan.Handler handler,
        [Description("Any day in the week (yyyy-MM-dd).")] DateOnly week,
        CancellationToken cancellationToken = default) =>
        handler.HandleAsync(week, User.GetHouseholdId(), cancellationToken);

    [McpServerTool(Name = "list_pantry", Title = "Basics we always have", ReadOnly = true, Idempotent = true)]
    [Description("The household's basics (\"har vi altid\": salt, olie, mel). Recipe lines for them start unticked in " +
                 "get_basket_checklist.")]
    public Task<List<string>> ListPantryAsync(ManagePantry.Handler handler, CancellationToken cancellationToken = default) =>
        handler.ListAsync(User.GetHouseholdId(), cancellationToken);

    [McpServerTool(Name = "add_to_pantry", Title = "Add a basic", Destructive = false, Idempotent = true)]
    [Description("Adds a basic the household always has ('olie'), so recipe lines for it start unticked. Returns all basics.")]
    public async Task<List<string>> AddToPantryAsync(
        ManagePantry.Handler handler, string name, CancellationToken cancellationToken = default) =>
        Unwrap(await handler.AddAsync(User.GetHouseholdId(), name, cancellationToken));

    [McpServerTool(Name = "remove_from_pantry", Title = "Remove a basic", Destructive = true, Idempotent = true)]
    [Description("Removes a basic, so recipe lines for it are ticked again. Returns the basics left.")]
    public async Task<List<string>> RemoveFromPantryAsync(
        ManagePantry.Handler handler, string name, CancellationToken cancellationToken = default) =>
        Unwrap(await handler.RemoveAsync(User.GetHouseholdId(), name, cancellationToken));

    [McpServerTool(Name = "get_meal_settings", Title = "Meal plan settings", ReadOnly = true, Idempotent = true)]
    [Description("The household's meal rhythm: the week template (seven characters Monday to Sunday: B = rugbrødsdag, " +
                 "1 or 2 = number of dishes, - = nothing), how many days before a dish may come again, and what the " +
                 "rugbrødsdag buys.")]
    public Task<MealSettings.Dto> GetMealSettingsAsync(MealSettings.Handler handler, CancellationToken cancellationToken = default) =>
        handler.GetAsync(User.GetHouseholdId(), cancellationToken);

    [McpServerTool(Name = "save_meal_settings", Title = "Change meal plan settings", Destructive = false, Idempotent = true)]
    [Description("Changes the meal rhythm from get_meal_settings. Omitted fields stay as they are; breadDay replaces " +
                 "all the rugbrødsdag's items.")]
    public async Task<MealSettings.Dto> SaveMealSettingsAsync(
        MealSettings.Handler handler,
        [Description("Seven characters Monday to Sunday: B, 1, 2 or -, e.g. '1111B2-'.")] string? template = null,
        [Description("Days before a dish may be suggested again, 0-365.")] int? repeatAfterDays = null,
        [Description("What the rugbrødsdag buys, e.g. [{ text: 'Rugbrød' }, { text: 'Leverpostej', quantity: '1 bakke' }].")]
        List<MealSettings.Line>? breadDay = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.SaveAsync(new MealSettings.Body(template, repeatAfterDays, breadDay), User.GetHouseholdId(),
            cancellationToken));

    private static T Unwrap<T>(Result<T> result) =>
        result.IsSuccess ? result.Value! : throw new McpException(result.Error!.Message);
}
