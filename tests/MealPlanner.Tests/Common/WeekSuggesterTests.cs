using MealPlanner.Api.Common.Meals;
using Slot = MealPlanner.Api.Common.Meals.WeekTemplate.Slot;

namespace MealPlanner.Tests.Common;

public class WeekSuggesterTests
{
    private static readonly DateOnly Today = new(2026, 11, 7);
    private static readonly DateOnly Monday = new(2026, 11, 9);

    private static RecipeCatalog.Card Dish(int id, string name, decimal saving, DateOnly? lastEaten = null,
        DateOnly? plannedOn = null, bool breadDay = false, params string[] mains) =>
        new(id, name, 30, true, breadDay, [.. mains], lastEaten, plannedOn, saving, [], [.. mains]);

    private static WeekSuggester.Proposal Suggest(params RecipeCatalog.Card[] recipes) =>
        WeekSuggester.Suggest(WeekTemplate.Parse(WeekTemplate.Default), Monday, recipes, Today, repeatAfterDays: 21);

    [Fact]
    public void Template_parses_and_formats_monday_to_sunday()
    {
        Slot[] slots = WeekTemplate.Parse("B121--2");

        Assert.Equal([Slot.BreadDay, Slot.Dish1, Slot.Dish2, Slot.Dish1, Slot.None, Slot.None, Slot.Dish2], slots);
        Assert.Equal("B121--2", WeekTemplate.Format(slots));
        Assert.False(WeekTemplate.IsValid("B12"));
        Assert.False(WeekTemplate.IsValid("X121--2"));
    }

    [Fact]
    public void Two_dishes_with_the_best_saving_go_on_the_template_days()
    {
        var proposal = Suggest(
            Dish(1, "Pasta med kødsauce", 30, mains: "oksekød"),
            Dish(2, "Pizza", 20, mains: "skinke"),
            Dish(3, "Suppe", 5, mains: "porrer"),
            Dish(9, "Rugbrødsdag", 50, breadDay: true));

        Assert.Equal("Pasta med kødsauce", proposal.Dish1!.Name);
        Assert.Equal("Pizza", proposal.Dish2!.Name);
        Assert.Equal(["Rugbrødsdag", "Pasta med kødsauce", "Pizza", "Pasta med kødsauce", null, null, "Pizza"],
            proposal.Days.Select(d => d.Recipe));
        Assert.Equal(["Suppe"], proposal.Alternatives.Select(a => a.Name));
    }

    [Fact]
    public void Dishes_eaten_within_the_repeat_window_are_left_out()
    {
        var proposal = Suggest(
            Dish(1, "Pasta", 30, lastEaten: Today.AddDays(-10)),
            Dish(2, "Pizza", 20, lastEaten: Today.AddDays(-21)),
            Dish(3, "Suppe", 5));

        Assert.Equal(["Pizza", "Suppe"], [proposal.Dish1!.Name, proposal.Dish2!.Name]);
        Assert.False(proposal.RepeatRuleRelaxed);
    }

    [Fact]
    public void Tilbehør_is_never_suggested_even_when_too_few_dishes_are_rested()
    {
        var chilimayo = Dish(5, "Chilimayo", 40) with { IsSide = true };

        var proposal = Suggest(chilimayo, Dish(1, "Pasta", 30), Dish(2, "Pizza", 20, lastEaten: Today.AddDays(-3)));

        Assert.DoesNotContain("Chilimayo", Names(proposal));
        Assert.Equal(["Pasta", "Pizza"], [proposal.Dish1!.Name, proposal.Dish2!.Name]);
    }

    [Fact]
    public void Dish_planned_in_another_week_is_left_out() =>
        Assert.DoesNotContain("Pasta", Names(Suggest(
            Dish(1, "Pasta", 30, plannedOn: Monday.AddDays(9)), Dish(2, "Pizza", 20), Dish(3, "Suppe", 5))));

    [Fact]
    public void Dish_two_avoids_the_main_ingredient_of_dish_one()
    {
        var proposal = Suggest(
            Dish(1, "Lasagne", 30, mains: "oksekød"),
            Dish(2, "Chili con carne", 25, mains: "oksekød"),
            Dish(3, "Kylling i karry", 10, mains: "kylling"));

        Assert.Equal("Kylling i karry", proposal.Dish2!.Name);
    }

    [Fact]
    public void Never_eaten_wins_a_tie_on_saving() =>
        Assert.Equal("Ny ret", Suggest(Dish(1, "Gammel ret", 10, lastEaten: Today.AddDays(-60)), Dish(2, "Ny ret", 10)).Dish1!.Name);

    [Fact]
    public void Too_few_rested_dishes_fall_back_to_the_longest_rested()
    {
        var proposal = Suggest(
            Dish(1, "Pasta", 30, lastEaten: Today.AddDays(-3)),
            Dish(2, "Pizza", 20, lastEaten: Today.AddDays(-12)));

        Assert.Equal(["Pizza", "Pasta"], [proposal.Dish1!.Name, proposal.Dish2!.Name]);
        Assert.True(proposal.RepeatRuleRelaxed);
    }

    [Fact]
    public void The_bread_day_is_never_suggested_as_a_dish() =>
        Assert.DoesNotContain("Rugbrødsdag", Names(Suggest(Dish(9, "Rugbrødsdag", 99, breadDay: true), Dish(1, "Pasta", 1))));

    private static List<string?> Names(WeekSuggester.Proposal p) =>
        [p.Dish1?.Name, p.Dish2?.Name, .. p.Alternatives.Select(a => a.Name)];
}
