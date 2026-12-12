using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.MealPlans;
using MealPlanner.Api.Features.Recipes;

namespace MealPlanner.Tests.Features.Recipes;

/// <summary>Reading a whole recipe, deleting it and renaming it by id.</summary>
public class RecipeUpkeepTests : IDisposable
{
    private readonly TestDb testDb = new();
    private readonly int householdId;
    private readonly int otherHouseholdId;

    public RecipeUpkeepTests()
    {
        (householdId, _) = testDb.SeedHousehold("REMA 1000");
        using var db = testDb.NewContext();
        var other = new Household { Name = "Andre", Latitude = 55, Longitude = 10, RadiusMeters = 1000 };
        db.Households.Add(other);
        db.SaveChanges();
        otherHouseholdId = other.Id;
    }

    public void Dispose() => testDb.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Get_returns_every_line_and_the_method_by_id_or_name()
    {
        var id = (await SaveAsync(new("Frikadeller", 4, 45, true,
            [new("hakket svinekød", "500 g", IsMain: true), new("løg", "1 stk"), new("agurk", "1 stk")], "Rør farsen.")))
            .Recipe.Id;

        var byId = await GetAsync(id, null);
        var byName = await GetAsync(null, "frikadeller");

        Assert.Equal(["hakket svinekød", "løg", "agurk"], byId.Ingredients.Select(i => i.Text));
        Assert.Equal("Rør farsen.", byId.Method);
        Assert.Equal(id, byName.Id);
    }

    [Fact]
    public async Task Get_without_id_or_name_is_invalid()
    {
        var result = await new GetRecipes.Handler(testDb.NewContext()).GetOneAsync(null, null, householdId, Ct);

        Assert.Equal(ErrorKind.Invalid, result.Error!.Kind);
    }

    [Fact]
    public async Task Delete_removes_the_recipe_and_its_plan_days()
    {
        var id = (await SaveAsync(Dish("Frikadeller"))).Recipe.Id;
        var plan = await new SaveMealPlan.Handler(testDb.NewContext()).HandleAsync(new SaveMealPlan.Command(
            new DateOnly(2026, 12, 14), [new(new DateOnly(2026, 12, 15), id), new(new DateOnly(2026, 12, 17), id)]),
            householdId, Ct);
        Assert.True(plan.IsSuccess, plan.Error?.Message);

        var result = await new DeleteRecipe.Handler(testDb.NewContext()).HandleAsync(id, householdId, Ct);

        Assert.Equal(("Frikadeller", 2), (result.Value!.Name, result.Value.DaysRemoved));
        using var db = testDb.NewContext();
        Assert.False(db.Recipes.Any(r => r.Id == id));
        Assert.False(db.MealPlanEntries.Any());
    }

    [Fact]
    public async Task Delete_of_another_households_recipe_is_not_found()
    {
        var id = (await SaveAsync(Dish("Frikadeller"))).Recipe.Id;

        var result = await new DeleteRecipe.Handler(testDb.NewContext()).HandleAsync(id, otherHouseholdId, Ct);

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
    }

    [Fact]
    public async Task Save_with_recipeId_renames_the_recipe()
    {
        var id = (await SaveAsync(Dish("Frikadeller og agurkesalat"))).Recipe.Id;

        var renamed = await SaveAsync(Dish("Frikadeller") with { RecipeId = id });

        Assert.Equal((id, "Frikadeller", true), (renamed.Recipe.Id, renamed.Recipe.Name, renamed.Replaced));
        using var db = testDb.NewContext();
        Assert.Equal(["Frikadeller"], db.Recipes.Select(r => r.Name));
    }

    [Fact]
    public async Task Save_with_recipeId_to_a_name_another_recipe_has_is_invalid()
    {
        var id = (await SaveAsync(Dish("Frikadeller og agurkesalat"))).Recipe.Id;
        await SaveAsync(Dish("Frikadeller"));

        var result = await new AddRecipe.Handler(testDb.NewContext())
            .HandleAsync(Dish("Frikadeller") with { RecipeId = id }, householdId, Ct);

        Assert.Equal(ErrorKind.Invalid, result.Error!.Kind);
    }

    [Fact]
    public async Task Save_with_another_households_recipeId_is_not_found()
    {
        var id = (await SaveAsync(Dish("Frikadeller"))).Recipe.Id;

        var result = await new AddRecipe.Handler(testDb.NewContext())
            .HandleAsync(Dish("Lasagne") with { RecipeId = id }, otherHouseholdId, Ct);

        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        using var db = testDb.NewContext();
        Assert.Equal("Frikadeller", db.Recipes.Single(r => r.Id == id).Name);
    }

    private static AddRecipe.Command Dish(string name) =>
        new(name, 4, 30, true, [new("hakket svinekød", "500 g", IsMain: true)]);

    private async Task<AddRecipe.Response> SaveAsync(AddRecipe.Command command)
    {
        var result = await new AddRecipe.Handler(testDb.NewContext()).HandleAsync(command, householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<MealPlanner.Api.Common.Meals.RecipeViews.RecipeDto> GetAsync(int? id, string? name)
    {
        var result = await new GetRecipes.Handler(testDb.NewContext()).GetOneAsync(id, name, householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }
}
