using MealPlanner.Api.Domain;

namespace MealPlanner.Tests.Domain;

public class OfferTests
{
    private static Offer Create(string heading, string? description = null,
        string from = "2026-10-30T23:00:00+00:00", string to = "2026-11-06T22:59:59+00:00")
    {
        var offer = new Offer();
        offer.Update(heading, description, 10m, null, DateTimeOffset.Parse(from), DateTimeOffset.Parse(to));
        return offer;
    }

    [Fact]
    public void Validity_uses_danish_dates_for_tjek_end_of_day()
    {
        // Netto, Saturday 31/10 to Friday 6/11 as delivered by Tjek.
        var offer = Create("Æg");

        Assert.Equal(new DateOnly(2026, 10, 31), offer.FirstValidDay);
        Assert.Equal(new DateOnly(2026, 11, 6), offer.LastValidDay);
        Assert.True(offer.IsValidOn(new DateOnly(2026, 11, 6)));
        Assert.False(offer.IsValidOn(new DateOnly(2026, 11, 7)));
        Assert.False(offer.IsValidOn(new DateOnly(2026, 10, 30)));
    }

    [Fact]
    public void Validity_treats_local_midnight_end_as_the_day_before()
    {
        var offer = Create("Æg", to: "2026-11-06T23:00:00+00:00");

        Assert.Equal(new DateOnly(2026, 11, 6), offer.LastValidDay);
    }

    [Fact]
    public void Validity_handles_summer_time_start()
    {
        // Lidl "fast lav pris" started 3/5 (CEST, UTC+2).
        var offer = Create("Piskefløde", from: "2026-05-02T22:00:00+00:00", to: "2026-12-31T22:59:59+00:00");

        Assert.Equal(new DateOnly(2026, 5, 3), offer.FirstValidDay);
        Assert.Equal(new DateOnly(2026, 12, 31), offer.LastValidDay);
    }

    [Theory]
    [InlineData("MADVÆRKET Piskefløde", "Fast lav pris / 36 % fedt. 500 ml.", true)]
    [InlineData("Dansk mørbrad af gris", "1500-2100 g.", false)]
    public void Everyday_price_comes_from_text(string heading, string description, bool expected)
    {
        Assert.Equal(expected, Create(heading, description).IsEverydayPrice);
    }

    [Fact]
    public void Everyday_price_from_very_long_validity()
    {
        var offer = Create("Smør", from: "2026-05-02T22:00:00+00:00", to: "2026-12-31T22:59:59+00:00");
        Assert.True(offer.IsEverydayPrice);
    }

    [Fact]
    public void Christmas_menu_running_twelve_weeks_is_not_an_everyday_price()
    {
        var offer = Create("ANDEMENU", "Perfekt til julens gode stunder",
            from: "2026-10-07T22:00:00+00:00", to: "2026-12-31T22:59:59+00:00");
        Assert.False(offer.IsEverydayPrice);
    }

    [Theory]
    [InlineData("10 stk. Str. M/L.\nGælder kun med Netto+ appen", true)]
    [InlineData("Medlemspris. 500 g", true)]
    [InlineData("Klasse 1. 1 kg. Pr. kg 15,00", false)]
    public void Requires_app_or_membership(string description, bool expected)
    {
        Assert.Equal(expected, Create("Vare", description).RequiresAppOrMembership);
    }

    [Theory]
    [InlineData("500-850 g. Kg-pris maks. 140,00. Maks. 3  poser pr. kunde. 1 pose", 3)]
    [InlineData("Max 2 stk. pr. kunde", 2)]
    [InlineData("Kg-pris maks. 140,48. 4 stk.", null)]
    public void Max_per_customer(string description, int? expected)
    {
        Assert.Equal(expected, Create("Vare", description).MaxPerCustomer);
    }

    private static Offer Priced(decimal price, string description, decimal? tjekPrePrice = null, string heading = "Vare")
    {
        var offer = new Offer();
        offer.Update(heading, description, price, tjekPrePrice,
            DateTimeOffset.Parse("2026-11-06T23:00:00+00:00"), DateTimeOffset.Parse("2026-11-13T22:59:59+00:00"));
        return offer;
    }

    // Real Tjek texts of 7/11 2026.
    [Theory]
    [InlineData(12, "450 g Ved køb af flere end 6 stk. pr. dag er prisen 24.95 pr. stk.", 24.95)]              // REMA
    [InlineData(25, "Ved køb af flere end 6 stk. pr. variant pr. dag er prisen op til 34.95 pr. stk.\nFrost", 34.95)]
    [InlineData(9.97, "200-215 g.\nPr. kg max. 49,85\nNormalpris op til 23,95\nSPAR OP TIL 13,98", 23.95)]    // Netto
    [InlineData(299, "200 W MULTIOPLADER TIL KUN 299 KR.\nNormalpris 599 kr.", 599.0)]                           // Løvbjerg
    [InlineData(69, "Før-pris 79,95.\nSpar 10,95", 79.95)]                                                    // Kvickly
    [InlineData(99, "Før-pris 134,95 / 129,95 / 99,95. Spar 30,95-65,95.", null)]                            // variants
    [InlineData(50, "Før-pris 149,95 / Før-pris 84,95. Spar 34,95-99,95.", null)]
    [InlineData(10, "110-165 g. Kg-pris maks. 90,91. 1 pose.", null)]
    public void Normal_price_comes_from_the_text(decimal price, string description, double? expected) =>
        Assert.Equal((decimal?)expected, Priced(price, description).PrePrice);

    [Fact]
    public void Rema_quantity_limit_is_both_the_limit_and_the_normal_price()
    {
        var offer = Priced(12, "450 g Ved køb af flere end 6 stk. pr. dag er prisen 24.95 pr. stk.", tjekPrePrice: 24.95m);

        Assert.Equal(24.95m, offer.PrePrice);
        Assert.Equal(6, offer.MaxPerCustomer);
        Assert.Equal(1, offer.BuyCount);
    }

    [Theory]
    [InlineData("Ta' 2 for 15,00", 2)]
    [InlineData("3 stk. for 50", 3)]
    [InlineData("Stk.-pris 8,00 ved køb af 5 stk. 5 stk.", 5)]                                         // Kvickly klejner
    [InlineData("Flere varianter. 2 x 33 x 33 cm. 3-lag. 20 stk. Stk.-pris 0,62. 2 pakker", 2)]       // servietter
    [InlineData("Flere varianter. 3 x 10-60 stk. Stk.-pris maks. 3,63. 3 pakker", 3)]
    [InlineData("Før-pris 129,95 pr. fl.\nSpar 380,70\n6 flasker\nVinavisen.dk 2", 6)]
    [InlineData("Kg-pris maks. 140,48. 4 stk.", 1)]                                                    // one package of 4
    [InlineData("Str. S/M/L. 10 stk. Stk.-pris 3,40. 1 bakke.", 1)]
    [InlineData("8 x 50 cl. 24 x 25 cl. + pant.", 1)]
    [InlineData("3-lags. 18 ruller. 2250 g / pk. Pr. kg 15,53", 1)]                                  // Lidl toiletpapir
    [InlineData("Flere varianter. 450-650 g. Kg-pris maks. 122,22.\n2 pakker.", 2)]                  // Kvickly pakkemarked
    [InlineData("Ved køb af flere end 6 stk. pr. dag er prisen 24.95 pr. stk.", 1)]
    [InlineData("3 for 2 på hele sortimentet", 1)]
    [InlineData("500 g for 20 kr.", 1)]
    public void Buy_count_comes_from_the_text(string description, int expected) =>
        Assert.Equal(expected, Priced(10, description).BuyCount);

    [Fact]
    public void A_bundle_pre_price_from_tjek_becomes_one_pieces()
    {
        Assert.Equal(20m, Priced(30, "2 for 30", tjekPrePrice: 40m).PrePrice);
        Assert.Equal(7.95m, Priced(15, "Ta' 2 for 15,00", tjekPrePrice: 7.95m).PrePrice);
    }

    [Fact]
    public void Automatic_matches_never_overwrite_a_manual_mapping()
    {
        var offer = Create("Kyllingebryst");
        offer.MapManually([7]);

        var changed = offer.SetMatchedIngredients([1, 2]);

        Assert.False(changed);
        Assert.Equal([7], offer.Ingredients.Select(i => i.IngredientId));
    }

    [Fact]
    public void Automatic_matches_replace_previous_automatic_matches()
    {
        var offer = Create("Flæsk i skiver eller koteletter");
        offer.SetMatchedIngredients([1, 2]);

        Assert.True(offer.SetMatchedIngredients([2, 3]));
        Assert.Equal([2, 3], offer.Ingredients.Select(i => i.IngredientId).Order());
        Assert.False(offer.SetMatchedIngredients([3, 2]));
    }
}
