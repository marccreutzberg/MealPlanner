using MealPlanner.Api.Domain;

namespace MealPlanner.Tests.Domain;

/// <summary>Price per kilo or litre: as printed in the offer, else worked out from the package size.</summary>
public class UnitPriceTests
{
    [Theory]
    // The texts from the chains, as they come from Tjek.
    [InlineData("Cheasy skyr", "1 kg. Kg-pris 20,00. 1 stk.", 20, "20.00", "kg")]
    [InlineData("MADVÆRKET Skyr naturel", "1000 g / stk. Pr. kg 19,95", 19.95, "19.95", "kg")]
    [InlineData("Frikadeller", "Frost / 468-800 g / Max. 64,00 pr. kg", 30, "64.00", "kg")]
    [InlineData("Luftig skyr", "125-150 g. Kg-pris maks. 64,00. 1 stk.", 8, "64.00", "kg")]
    [InlineData("Mælk", "1,5 liter. Literpris 7,33. 1 stk.", 11, "7.33", "l")]
    [InlineData("Rødvin", "750 ml. Pr. l 66,60", 49.95, "66.60", "l")]
    [InlineData("Kildevand", "24 x 33 cl. + pant. / Pr. liter 9,97", 79, "9.97", "l")]
    [InlineData("Chips", "42-255 g. Pr. kg max. 476,19", 20, "476.19", "kg")]
    [InlineData("Vin", "75 cl, 13.5% / 78.67 pr. liter", 59, "78.67", "l")]
    // Kvickly's price per wash is not a unit price; the litre price after it is.
    [InlineData("Vaskemiddel", "13-14 vaske/850 ml. Pris pr. vask maks. 2,15/ literpris 32,94. 1 stk.", 28, "32.94", "l")]
    public void Printed_unit_price_is_used(string heading, string description, decimal price, string expected, string unit)
    {
        var result = UnitPrice.For(heading, description, price);

        Assert.Equal(new UnitPrice(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), unit), result);
    }

    [Theory]
    [InlineData("Stay Strong skyr", "500 g. 1 stk.", 18, "36.00", "kg")]
    // A range gives the lowest price per kilo: the price over the largest package.
    [InlineData("Luftig skyr", "125-150 g. 1 stk.", 8, "53.33", "kg")]
    [InlineData("Fanta", "1,5 l", 10, "6.67", "l")]
    [InlineData("Øl", "30 x 33 cl", 99, "10.00", "l")]
    [InlineData("Smør 250 g", null, 15, "60.00", "kg")]
    public void Unit_price_is_worked_out_from_the_size(string heading, string? description, decimal price, string expected, string unit)
    {
        var result = UnitPrice.For(heading, description, price);

        Assert.Equal(new UnitPrice(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), unit), result);
    }

    [Theory]
    [InlineData("Dr. Oetker dessert, Milka el. Oreo snack, Rice'n'go el. Skyr", "Flere varianter")]
    [InlineData("Skrabeæg", "10 stk.")]
    [InlineData("Kyllingebryst", "PR. 1/2 KG")]
    public void No_unit_price_without_a_size(string heading, string description) =>
        Assert.Null(UnitPrice.For(heading, description, 20m));

    [Fact]
    public void Offer_stores_its_unit_price_when_fetched()
    {
        var offer = new Offer();

        offer.Update("Stay Strong skyr", "500 g. Kg-pris 36,00. 1 stk.", 18m, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(6));

        Assert.Equal((36.00m, "kg"), (offer.UnitPrice, offer.UnitPriceUnit));
    }

    [Fact]
    public void Two_for_offers_divide_by_one_piece()
    {
        var offer = new Offer();

        offer.Update("Skyr", "2 for 30. 1 kg", 30m, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(6));

        Assert.Equal((15.00m, "kg"), (offer.UnitPrice, offer.UnitPriceUnit));
    }
}
