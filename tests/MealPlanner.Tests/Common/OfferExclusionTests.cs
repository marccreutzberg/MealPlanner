using MealPlanner.Api.Common.Matching;

namespace MealPlanner.Tests.Common;

/// <summary>
/// The vegetable squash against the squash soft drinks, with the real Tjek offers of 7/11 2026. "Squash" stands alone
/// in Løvbjerg's list of drinks, so only an exclusion over the whole offer ("pant") keeps the drinks out.
/// </summary>
public class OfferExclusionTests
{
    private static IngredientMatcher Matcher(List<string>? offerExclusions) =>
        new([new(1, "Squash", ["squash"], ["tuborg", "sodavand"], offerExclusions)]);

    public static TheoryData<string, string, bool> Offers => new()
    {
        { "Coca-Cola, Fanta eller Tuborg Squash", "33 cl. Ex. pant Kasse med 24 stk.", false },
        { "Coca-Cola, Fanta eller Squash sodavand", "1,5 liter. + pant. Pr. liter 6,67", false },
        { "Coca Cola, Fanta, Squash, Sprite Zero el. Monster energidrik", "Flere varianter 50-150 cl Pr ltr max 19,98 Excl pant", false },
        { "Coca-Cola, Fanta, Sprite eller Tuborg Squash*", "150 cl. Literpris 6,67 + pant. 1 flaske", false },
        { "Squash", "Udenlandsk Pr. stk.", true },
        { "Squash", "Klasse 1. Pr. stk. 5,00", true },
        { "Peberfrugt, squash, aubergine el. forårsløg", "Udenlandske kl. 1", true },
    };

    [Theory]
    [MemberData(nameof(Offers))]
    public void Pant_anywhere_in_the_offer_keeps_the_drinks_off_the_vegetable(string heading, string description, bool isSquash) =>
        Assert.Equal(isSquash, Matcher(["pant"]).Match(heading, description).Contains(1));

    [Fact]
    public void Without_it_the_lone_squash_in_a_list_of_drinks_matches() =>
        Assert.Contains(1, Matcher(null).Match("Coca Cola, Fanta, Squash, Sprite Zero el. Monster energidrik", "Excl pant"));

    [Fact]
    public void Offer_exclusions_are_whole_words() =>
        Assert.Contains(1, Matcher(["pant"]).Match("Squash", "Pantelånerens bedste"));
}
