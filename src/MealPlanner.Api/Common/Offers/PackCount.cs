using System.Globalization;
using System.Text.RegularExpressions;

namespace MealPlanner.Api.Common.Offers;

/// <summary>
/// How many of an offer's packages an item's amount takes. "16 stk." pitabrød is 16 breads, not 16 bags, and
/// "10 stk." æg is one tray of ten: the offer's own size ("10 stk.", "500 g") settles it where the text gives one.
/// </summary>
public static partial class PackCount
{
    private const int Max = 24;

    // A wanted amount a little over one package still takes one ("600 g" spaghetti of a "500 g" pack), like the
    // tolerance in PackageSize.Fits.
    private const decimal Slack = 0.25m;

    /// <param name="quantity">The item's amount: "16 stk.", "2 pakker", "3", "ca. 1 kg".</param>
    /// <param name="offerTexts">The offer's heading and description, the heading first.</param>
    public static int For(string? quantity, params string?[] offerTexts)
    {
        if (string.IsNullOrWhiteSpace(quantity)) return 1;
        var text = quantity.Trim();

        var counted = Counted().Match(text);
        if (counted.Success)
        {
            var n = int.Parse(counted.Groups["n"].Value, CultureInfo.InvariantCulture);
            if (n is < 1 or >= 100) return 1;
            // "3" and "2 bakker" already count packages.
            if (!counted.Groups["pieces"].Success) return n;

            // "16 stk." counts pieces: a pack of "10 stk." holds ten; a pack sold by weight ("pitabrød 420 g") holds
            // an unknown number, so it is one pack; an offer that says neither is sold by the piece ("Icebergsalat").
            foreach (var offerText in offerTexts)
                if (PiecesPerPack(offerText) is { } perPack) return Clamp(Math.Ceiling((decimal)n / perPack));
            return offerTexts.Any(t => PackageSize.Parse(t) is not null) ? 1 : n;
        }

        // "ca. 1 kg" hytteost of a "500 g" tub is two tubs; without a size in the offer it stays one package.
        if (PackageSize.Parse(text) is { } wanted
            && offerTexts.Select(PackageSize.Parse).FirstOrDefault(p => p is not null) is { } pack
            && pack.IsVolume == wanted.IsVolume && pack.Max > 0)
            return Clamp(Math.Ceiling(wanted.Max / pack.Max - Slack));

        return 1;
    }

    /// <summary>"10 stk." -> 10, "64-70 stk." -> 70 (the bigger pack, so the count is not overstated).</summary>
    private static int? PiecesPerPack(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var match = PackPieces().Match(text);
        if (!match.Success) return null;
        var pieces = int.Parse((match.Groups["max"].Success ? match.Groups["max"] : match.Groups["min"]).Value,
            CultureInfo.InvariantCulture);
        return pieces > 0 ? pieces : null;
    }

    private static int Clamp(decimal count) => (int)Math.Clamp(count, 1, Max);

    [GeneratedRegex(@"^(?:ca\.?\s*)?(?<n>\d+)\s*(?:(?<pieces>stk\.?)|bakker?|pk\.?|pakker?|poser?|flasker?|dåser?|ruller?|glas)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex Counted();

    // "10 stk." in "10 stk. Str. M/L", but not a limit ("flere end 6 stk. pr. dag", "max. 2 stk.") or a multi-buy
    // ("3 stk. for 50", which is already priced per piece).
    [GeneratedRegex(@"(?<!(?:end|af|max\.?|maks\.?|til)\s+)(?<![\d/.,])(?<min>\d+)(?:\s*-\s*(?<max>\d+))?\s*stk\b(?!\.?\s*for\b)",
        RegexOptions.IgnoreCase)]
    private static partial Regex PackPieces();
}
