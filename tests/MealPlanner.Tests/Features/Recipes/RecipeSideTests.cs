using MealPlanner.Api.Features.MealPlans;
using MealPlanner.Api.Features.Recipes;
using MealPlanner.Api.Common.Results;

namespace MealPlanner.Tests.Features.Recipes;

/// <summary>Tilbehør ("chilimayo") is kept with its ingredients but never offered or planned as a dinner.</summary>
public class RecipeSideTests : IDisposable
{
    private readonly TestDb testDb = new();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero));
    private readonly int householdId;

    public RecipeSideTests() => (householdId, _) = testDb.SeedHousehold("REMA 1000");

    public void Dispose() => testDb.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Tilbehør_is_saved_but_not_suggested()
    {
        var mayo = await SaveAsync("Chilimayo", isSide: true);
        await SaveAsync("Pasta med kødsauce", isSide: false);

        Assert.True(mayo.Recipe.IsSide);
        var suggestions = await new SuggestMeals.Handler(testDb.NewContext(), clock)
            .HandleAsync(new SuggestMeals.Query(10), householdId, Ct);
        Assert.Equal(["Pasta med kødsauce"], suggestions.Value!.Suggestions.Select(s => s.Name));
    }

    [Fact]
    public async Task Tilbehør_cannot_be_put_on_a_day()
    {
        var mayo = await SaveAsync("Chilimayo", isSide: true);

        var result = await new SaveMealPlan.Handler(testDb.NewContext()).HandleAsync(
            new SaveMealPlan.Command(new DateOnly(2026, 11, 23), [new(new DateOnly(2026, 11, 24), mayo.Recipe.Id)]),
            householdId, Ct);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Invalid, result.Error!.Kind);
    }

    private async Task<AddRecipe.Response> SaveAsync(string name, bool isSide)
    {
        var result = await new AddRecipe.Handler(testDb.NewContext()).HandleAsync(new AddRecipe.Command(name, 4, 10, true,
            [new("kvark", "200 g", IsMain: true), new("sriracha", "2 tsk")], IsSide: isSide), householdId, Ct);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }
}
