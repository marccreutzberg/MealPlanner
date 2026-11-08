using MealPlanner.Api.Common.Offers;
using static MealPlanner.Api.Common.Stores.StoreSelector;

namespace MealPlanner.Tests.Common;

/// <summary>The trip of Sunday 8/11 2026: "16 stk." pitabrød was priced as 16 bags (352 kr.) and 10 eggs as 10 trays.</summary>
public class PackCountTests
{
    [Theory]
    // Pieces against the offer's own piece count: one tray of ten eggs.
    [InlineData("10 stk.", "ØGO Økologiske æg", "10 stk. Str. M/L. Pr. stk. 3,00", 1)]
    [InlineData("12 stk.", "ØGO Økologiske æg", "10 stk. Str. M/L. Pr. stk. 3,00", 2)]
    [InlineData("80 stk.", "Neophos Opvasketabs", "64-70 stk. Partivare. Max. 1.39 pr. stk.", 2)]
    // Pieces against a pack sold by weight: the number of breads in the bag is unknown, so one bag.
    [InlineData("16 stk.", "Salling Princip pitabrød", "420 g. Pr. kg 52,38", 1)]
    // Nothing said about the pack: sold by the piece.
    [InlineData("2 stk.", "Icebergsalat", "Spanien. Klasse 1", 2)]
    [InlineData("2 stk.", "Icebergsalat", null, 2)]
    // A limit or a multi-buy is not a pack size.
    [InlineData("4 stk.", "Karolines Køkken Risalamande", "450 g Ved køb af flere end 6 stk. pr. dag er prisen 24.95 pr. stk.", 1)]
    [InlineData("4 stk.", "Avocado", "3 stk. for 20", 4)]
    // Packages are packages.
    [InlineData("2 dåser", "Tun i vand", "185 g", 2)]
    [InlineData("2 pakker", "Kogt skinke", "100 g", 2)]
    [InlineData("3", "Mælk", "1 liter", 3)]
    // Weight and volume against the pack's size, rounded up with a little slack.
    [InlineData("ca. 1 kg", "Cheasy hytteost", "500 g. Pr. kg 40,00", 2)]
    [InlineData("800 g", "Den Grønne Slagter pålæg eller kalkunbacon", "70-100 g.\nPr. kg max. 142,86", 8)]
    [InlineData("600 g", "Spaghetti", "500 g", 1)]
    [InlineData("1 l", "Piskefløde", "250 ml", 4)]
    [InlineData("500 g", "Hakket oksekød", "400 g", 1)]
    [InlineData("1 kg", "Gulerødder", null, 1)]
    // Not an amount.
    [InlineData("2 fed", "Hvidløg", "3 stk.", 1)]
    [InlineData(null, "Pålæg", "50-200 g", 1)]
    public void Packs_follow_the_offers_size(string? quantity, string heading, string? description, int expected) =>
        Assert.Equal(expected, PackCount.For(quantity, heading, description));

    [Fact]
    public void The_heading_size_comes_before_the_description()
    {
        Assert.Equal(2, PackCount.For("12 stk.", "Pitabrød 6 stk.", "420 g"));
    }

    [Fact]
    public void A_trip_prices_sixteen_pitas_as_one_bag()
    {
        var netto = new Store(2, "Netto", true, null);
        var pita = new Offer(1, 2, "Salling Princip pitabrød", 22m, null, false, new DateOnly(2026, 11, 13),
            Description: "420 g. Pr. kg 52,38");
        var eggs = new Offer(2, 2, "ØGO Økologiske æg", 30m, null, false, new DateOnly(2026, 11, 13),
            Description: "10 stk. Str. M/L. Pr. stk. 3,00");
        Item Wanted(int id, string name, string quantity, Offer offer) =>
            new(id, name, null, quantity, null, null, false, [offer]);

        var plan = Distribute([netto], [2], [Wanted(1, "Pitabrød", "16 stk.", pita), Wanted(2, "Æg", "10 stk.", eggs)]);

        var items = Assert.Single(plan.Visits).Items;
        Assert.Equal([1, 1], items.Select(i => i.Count));
        Assert.Equal(52m, items.Sum(i => i.LinePrice));
    }
}
