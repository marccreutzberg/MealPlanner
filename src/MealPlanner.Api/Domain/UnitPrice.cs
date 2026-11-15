using System.Globalization;
using System.Text.RegularExpressions;
using MealPlanner.Api.Common.Offers;

namespace MealPlanner.Api.Domain;

/// <summary>
/// A price per kilo ("kg") or per litre ("l"), for comparing a small cup with a 1 kg tub. Read from the offer text
/// when the chain prints it; otherwise worked out from the package size.
/// </summary>
public readonly partial record struct UnitPrice(decimal Amount, string Unit)
{
    public const string Kilo = "kg";
    public const string Litre = "l";

    /// <summary>
    /// The printed unit price ("Kg-pris 20,00", "Pr. kg 19,95", "Max. 64,00 pr. kg", "Literpris 7,33"), else the
    /// price of one piece divided by the package size. A range ("125-150 g") gives the lowest price per kilo, i.e.
    /// the price over the largest package. Null for pieces ("10 stk.") and offers without a size.
    /// </summary>
    public static UnitPrice? For(string heading, string? description, decimal piecePrice)
    {
        var text = heading + "\n" + description;
        if (Printed(text) is { } printed) return printed;
        if (piecePrice <= 0) return null;

        var size = Size(heading) ?? Size(description);
        if (size is not { } s || s.Amount <= 0) return null;
        return new UnitPrice(decimal.Round(piecePrice / s.Amount, 2), s.Unit);
    }

    /// <summary>The unit price as the chain wrote it, or null.</summary>
    public static UnitPrice? Printed(string text)
    {
        var match = UnitFirstText().Match(text);
        if (!match.Success) match = AmountFirstText().Match(text);
        if (!match.Success) return null;
        var amount = decimal.Parse(match.Groups["amount"].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        return amount > 0 ? new UnitPrice(amount, Canonical(match.Groups["unit"].Value)) : null;
    }

    /// <summary>The largest package in kilos or litres. "30 x 33 cl" is 9,9 l; "125-150 g" is 0,15 kg.</summary>
    private static (decimal Amount, string Unit)? Size(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var multi = MultiPackText().Match(text);
        var count = 1;
        if (multi.Success) count = int.Parse(multi.Groups["count"].Value, CultureInfo.InvariantCulture);
        if (PackageSize.Parse(multi.Success ? text[multi.Groups["size"].Index..] : text) is not { } size) return null;
        // PackageSize is in millilitres or grams.
        return (size.Max * count / 1000m, size.IsVolume ? Litre : Kilo);
    }

    private static string Canonical(string unit) => unit.ToLowerInvariant() switch
    {
        "kg" or "kilo" => Kilo,
        _ => Litre,
    };

    // "Pr. kg 19,95", "Pr. kg max. 476,19", "Kg-pris maks. 64,00", "Literpris 7,33", "Pr. l 66,60", "Pr. liter 9,97".
    // Not Kvickly's "Pris pr. vask maks. 2,15" (a wash is no unit here).
    [GeneratedRegex(@"(?:\bpr\.?\s*(?<unit>kg|kilo|liter|ltr|l)\b|\b(?<unit>kg|kilo|liter)\s*-?\s*pris)\.?\s*(?:maks\.?|max\.?)?\s*(?:kr\.?\s*)?(?<amount>\d+(?:[.,]\d{1,2})?)",
        RegexOptions.IgnoreCase)]
    private static partial Regex UnitFirstText();

    // "Max. 64,00 pr. kg", "Max. 200.00 pr. kg", "78.67 pr. liter".
    [GeneratedRegex(@"(?<![\d.,])(?<amount>\d+[.,]\d{2})\s*(?:kr\.?\s*)?pr\.?\s*(?<unit>kg|kilo|liter|ltr|l)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AmountFirstText();

    // "30 x 33 cl", "6 x 1,5 l": the size counts that many times.
    [GeneratedRegex(@"(?<![\d.,])(?<count>\d{1,2})\s*[x×]\s*(?<size>\d+(?:[.,]\d+)?\s*(?:ml|cl|dl|ltr|liter|l|kg|g)\b)", RegexOptions.IgnoreCase)]
    private static partial Regex MultiPackText();
}
