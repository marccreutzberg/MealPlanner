using MealPlanner.Api.Domain;
using MealPlanner.Api.Features.MealPlans;
using MealPlanner.Api.Features.ShoppingList;
using MealPlanner.Api.Features.Staples;
using MealPlanner.Api.Common.Results;
using Microsoft.EntityFrameworkCore;

namespace MealPlanner.Tests.Features;

/// <summary>Removing items, pinning staples and the basics, as MCP and the app both do them.</summary>
public class HouseholdDataTests : IDisposable
{
    private readonly TestDb testDb = new();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
    private readonly int householdId, otherHouseholdId;

    public HouseholdDataTests()
    {
        (householdId, _) = testDb.SeedHousehold("REMA 1000");
        (otherHouseholdId, _) = testDb.SeedHousehold("Netto");
    }

    public void Dispose() => testDb.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Removing_deletes_only_the_households_own_items()
    {
        var (mine, theirs) = (Item(householdId, "Mælk"), Item(otherHouseholdId, "Smør"));

        var removed = await new RemoveItems.Handler(testDb.NewContext(), NullHub.Notifier())
            .RemoveAsync(householdId, [mine, theirs], Ct);
        var foreign = await new RemoveItems.Handler(testDb.NewContext(), NullHub.Notifier())
            .RemoveAsync(householdId, [theirs], Ct);

        Assert.Equal(1, removed.Value);
        Assert.Equal(ErrorKind.NotFound, foreign.Error!.Kind);
        using var db = testDb.NewContext();
        Assert.Equal(["Smør"], await db.ShoppingListItems.Select(i => i.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task Clearing_bought_leaves_what_is_still_to_buy()
    {
        Item(householdId, "Mælk", bought: true);
        Item(householdId, "Smør");

        var cleared = await new RemoveItems.Handler(testDb.NewContext(), NullHub.Notifier()).ClearBoughtAsync(householdId, Ct);

        Assert.Equal(1, cleared);
        using var db = testDb.NewContext();
        Assert.Equal(["Smør"], await db.ShoppingListItems.Select(i => i.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task Pinning_the_same_name_twice_keeps_one_pin_with_the_new_amount()
    {
        await Staples().PinAsync(householdId, "mælk", "2 l", Ct);
        await Staples().PinAsync(householdId, "Mælk", "3 l", Ct);

        var pinned = await Staples().ListPinnedAsync(householdId, Ct);
        Assert.Equal([("mælk", (string?)"3 l")], pinned.Select(p => (p.Name, p.DefaultQuantity)));
        Assert.True((await Staples().UnpinAsync(householdId, "MÆLK", Ct)).IsSuccess);
        Assert.Equal(ErrorKind.NotFound, (await Staples().UnpinAsync(householdId, "mælk", Ct)).Error!.Kind);
    }

    [Fact]
    public async Task Snoozing_needs_a_name()
    {
        Assert.Equal(ErrorKind.Invalid, (await Staples().SnoozeAsync(householdId, " ", Ct)).Error!.Kind);
        Assert.True((await Staples().SnoozeAsync(householdId, "Kaffe", Ct)).Value > DanishTime.Today(clock));
    }

    [Fact]
    public async Task Basics_are_kept_once_and_removing_an_unknown_one_fails()
    {
        await Pantry().AddAsync(householdId, "olie", Ct);
        var names = await Pantry().AddAsync(householdId, "Olie", Ct);

        Assert.Equal(["Olie"], names.Value);
        Assert.Equal(ErrorKind.NotFound, (await Pantry().RemoveAsync(householdId, "salt", Ct)).Error!.Kind);
        Assert.Empty((await Pantry().RemoveAsync(householdId, "OLIE", Ct)).Value!);
        Assert.Empty(await Pantry().ListAsync(otherHouseholdId, Ct));
    }

    private ManageStaples.Handler Staples() => new(testDb.NewContext(), clock, NullHub.Notifier());

    private ManagePantry.Handler Pantry() => new(testDb.NewContext());

    private int Item(int household, string name, bool bought = false)
    {
        using var db = testDb.NewContext();
        var list = db.ShoppingLists.FirstOrDefault(l => l.HouseholdId == household)
            ?? new MealPlanner.Api.Domain.ShoppingList { HouseholdId = household, Name = "Indkøbsliste" };
        var item = new ShoppingListItem { ShoppingList = list, Name = name, AddedAt = clock.Now, IsBought = bought };
        db.ShoppingListItems.Add(item);
        db.SaveChanges();
        return item.Id;
    }
}
