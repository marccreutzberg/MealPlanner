using System.Globalization;
using System.Text.RegularExpressions;

namespace MealPlanner.Api.Domain;

/// <summary>
/// App and membership prices written in the offer text (Lidl Plus, Netto+, Coop and Kvickly members).
/// Tjek has one price per offer; which one it is depends on the chain, so the text decides.
/// </summary>
/// <remarks>
/// Forms seen in November 2026:
/// - Coop/Kvickly "Pris ikke-medlem op til 55,00" (Tjek's price is the member price; "Medlemsspris 99,98" may follow).
/// - Netto "+ PRIS 14:" (the Netto+ price).
/// - Lidl "Med Lidl Plus³ -28 % 20,95" or "Med Lidl Plus³ 19,95" (Tjek's price is the Lidl Plus price, the number after
///   is the normal price) or "-39 %" alone.
/// - Unit prices before and after: Lidl "Pr. l 8,00 … Med Lidl Plus³ Pr. l 6,00", Netto "Pr. liter 60,00 Gælder kun med
///   Netto+ appen Pr. liter 52,00". The app price is the package price scaled by the two unit prices.
/// - Only "Gælder kun med Netto+ appen" or "Medlemspris": the whole offer needs the app; its price is the app price.
/// </remarks>
public static partial class OfferPricing
{
    public sealed record Result(decimal Price, decimal? AppPrice, bool RequiresApp);

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <param name="tjekPrice">The price Tjek delivered.</param>
    public static Result Parse(string text, decimal tjekPrice)
    {
        if (!AppOrMembershipText().IsMatch(text)) return new(tjekPrice, null, false);

        var nonMember = NonMemberPriceText().Match(text);
        if (nonMember.Success)
        {
            var normal = ParseAmount(nonMember.Groups["price"].Value)!.Value;
            var member = MemberPriceText().Match(text);
            var app = member.Success ? ParseAmount(member.Groups["price"].Value)!.Value : tjekPrice;
            return app < normal ? new(normal, app, true) : new(tjekPrice, tjekPrice, true);
        }

        var plus = NettoPlusPriceText().Match(text);
        if (plus.Success && ParseAmount(plus.Groups["price"].Value) is { } nettoPlus && nettoPlus < tjekPrice)
            return new(tjekPrice, nettoPlus, true);

        var lidl = LidlPlusText().Match(text);
        if (lidl.Success)
        {
            var after = text[(lidl.Index + lidl.Length)..];
            var normal = NormalPriceAfterMarkerText().Match(after);
            if (normal.Success && ParseAmount(normal.Groups["price"].Value) is { } normalPrice && normalPrice > tjekPrice)
                return new(normalPrice, tjekPrice, true);

            var percent = PercentAfterMarkerText().Match(after);
            if (percent.Success && int.Parse(percent.Groups["percent"].Value, Invariant) is > 0 and < 100 and var off)
                return new(decimal.Round(tjekPrice / (1 - off / 100m), 2), tjekPrice, true);
        }

        // Two unit prices for the same unit: the lower one is the app price per unit.
        var units = UnitPriceText().Matches(text)
            .Select(m => (Unit: m.Groups["unit"].Value.ToLowerInvariant().TrimEnd('.'), Price: ParseAmount(m.Groups["price"].Value)))
            .Where(u => u.Price is > 0)
            .ToList();
        for (var i = 0; i + 1 < units.Count; i++)
        {
            var (unit, normalUnit) = units[i];
            var app = units.Skip(i + 1).FirstOrDefault(u => SameUnit(u.Unit, unit));
            if (app.Price is { } appUnit && appUnit < normalUnit)
                return new(tjekPrice, decimal.Round(tjekPrice * appUnit / normalUnit!.Value, 2), true);
        }

        // Nothing else: the offer only applies with the app, at Tjek's price.
        return new(tjekPrice, tjekPrice, true);
    }

    /// <summary>A discount below this share of the normal price is too small to count ("Ta' 2 for 15", 7,95 each).</summary>
    public const decimal SmallDiscountShare = 0.10m;

    /// <summary>
    /// How many pieces the price buys: "2 for 15", "Ta' 3 stk. for 50", Kvickly "Stk.-pris 8,00 ved køb af 5 stk."
    /// and a closing "3 pakker" or "6 flasker". 1 for everything else.
    /// </summary>
    /// <remarks>A closing "4 stk." is not one: Kvickly writes the contents of one package that way.</remarks>
    public static int BuyCount(string text)
    {
        foreach (var pattern in new[] { CountForPriceText(), BuyingCountText(), ClosingPackagesText() })
        {
            var match = pattern.Match(text);
            if (match.Success && int.Parse(match.Groups["count"].Value, Invariant) is > 1 and < 25 and var count) return count;
        }
        return 1;
    }

    /// <summary>
    /// The normal price written in the text: "Normalpris op til 23,95" (Netto, Løvbjerg) or a single Kvickly
    /// "Før-pris 79,95". Several pre-prices ("Før-pris 134,95 / 129,95") belong to different variants: none is used.
    /// </summary>
    public static decimal? NormalPrice(string text)
    {
        var normal = NormalPriceText().Match(text);
        if (normal.Success) return ParseAmount(normal.Groups["price"].Value);

        var before = BeforePriceText().Matches(text);
        return before.Count == 1 && !before[0].Groups["more"].Success ? ParseAmount(before[0].Groups["price"].Value) : null;
    }

    public static decimal PerPiece(decimal price, int buyCount) =>
        buyCount > 1 ? decimal.Round(price / buyCount, 2) : price;

    /// <summary>The share of the normal price saved on one piece; null when the normal price is unknown.</summary>
    public static decimal? DiscountShare(decimal piecePrice, decimal? normalPrice) =>
        normalPrice is { } normal and > 0 ? Math.Max(0, (normal - piecePrice) / normal) : null;

    /// <summary>"20.53", "14,95", "10,-" -> decimal.</summary>
    public static decimal? ParseAmount(string text)
    {
        var cleaned = text.Trim().TrimEnd('-', '.', ',', ':').Replace(',', '.');
        return decimal.TryParse(cleaned, NumberStyles.AllowDecimalPoint, Invariant, out var value) ? value : null;
    }

    private static bool SameUnit(string a, string b) => Canonical(a) == Canonical(b);

    private static string Canonical(string unit) => unit switch
    {
        "liter" or "ltr" or "l" => "l",
        _ => unit,
    };

    // "Gælder kun med Netto+ appen", "Med Lidl Plus³", "Medlemspris", "Pris ikke-medlem", "kun for medlemmer".
    [GeneratedRegex(@"netto\+|lidl\s*plus|med\s+\S+\s+app(en)?\b|medlems{1,2}pris|medlemsrabat|pris\s+ikke-medlem|kun\s+for\s+medlemmer|coop\s+app",
        RegexOptions.IgnoreCase)]
    private static partial Regex AppOrMembershipText();

    [GeneratedRegex(@"pris\s+ikke-medlem\s+(?:op\s+til\s+)?(?<price>\d+(?:[.,]\d{1,2})?)", RegexOptions.IgnoreCase)]
    private static partial Regex NonMemberPriceText();

    [GeneratedRegex(@"medlems{1,2}pris\s+(?<price>\d+(?:[.,]\d{1,2})?)", RegexOptions.IgnoreCase)]
    private static partial Regex MemberPriceText();

    [GeneratedRegex(@"\+\s*pris\s*(?<price>\d+(?:[.,]\d{1,2})?)", RegexOptions.IgnoreCase)]
    private static partial Regex NettoPlusPriceText();

    // "Med Lidl Plus³", "Med Lidl Plus" (not "Pris uden Lidl Plus").
    [GeneratedRegex(@"med\s+lidl\s*plus", RegexOptions.IgnoreCase)]
    private static partial Regex LidlPlusText();

    // Right after the marker, optionally after "-28 %": a plain package price such as "20,95". No letters may come
    // first, so a unit price ("Pr. l 6,00") is never taken for it. "³" is not a decimal digit.
    [GeneratedRegex(@"^[^\p{L}\d]*(?:-\s*\d+\s*%[^\p{L}\d]*)?(?<price>\d+[.,]\d{2})")]
    private static partial Regex NormalPriceAfterMarkerText();

    [GeneratedRegex(@"^[^\p{L}\d]*-\s*(?<percent>\d+)\s*%")]
    private static partial Regex PercentAfterMarkerText();

    // "2 for 15", "Ta' 2 for 15,00", "3 stk. for 50", "2 for kun 9,95"; not "500 g for 20" (no unit but stk.) and not
    // "3 for 2" (a price has two digits or decimals).
    [GeneratedRegex(@"(?<![\d,.])(?<count>\d{1,2})\s*(?:stk\.?\s*)?for\s+(?:kun\s+)?(?:kr\.?\s*)?(?:\d{2}|\d[.,]\d)", RegexOptions.IgnoreCase)]
    private static partial Regex CountForPriceText();

    // "ved køb af 5 stk.", "v. køb af 2"; not REMA's "ved køb af flere end 6".
    [GeneratedRegex(@"v(?:ed|\.)\s*køb\s+af\s+(?<count>\d{1,2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex BuyingCountText();

    // Kvickly ends with what the price buys: "Stk.-pris 0,62. 2 pakker", "6 flasker". Not "18 ruller": the rolls in one pack.
    [GeneratedRegex(@"(?:^|\.\s+)(?<count>\d{1,2})\s+(?:pakker|bakker|flasker|poser|dåser|æsker)\.?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex ClosingPackagesText();

    // "Normalpris op til 23,95", "Normalpris 599 kr."
    [GeneratedRegex(@"normal\s*pris\s+(?:op\s+til\s+)?(?:kr\.?\s*)?(?<price>\d+(?:[.,]\d{1,2})?)", RegexOptions.IgnoreCase)]
    private static partial Regex NormalPriceText();

    // "Før-pris 79,95", "Førpris 79,95"; "more" catches "Før-pris 134,95 / 129,95".
    [GeneratedRegex(@"før-?\s*pris\s+(?<price>\d+(?:[.,]\d{1,2})?)(?<more>\s*/\s*(?:før-?\s*pris\s+)?\d)?", RegexOptions.IgnoreCase)]
    private static partial Regex BeforePriceText();

    // "Pr. l 8,00", "Pr. liter 60,00", "Pr. kg max. 137,50", "Pr. stk. 12,50".
    [GeneratedRegex(@"pr\.?\s*(?<unit>kg|liter|ltr|l|stk\.?)\s+(?:maks\.?\s+|max\.?\s+)?(?<price>\d+(?:[.,]\d{1,2})?)", RegexOptions.IgnoreCase)]
    private static partial Regex UnitPriceText();
}
