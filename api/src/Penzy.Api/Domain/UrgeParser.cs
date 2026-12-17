using System.Globalization;
using System.Text.RegularExpressions;

namespace Penzy.Api.Domain;

/// <summary>
/// Turns a spoken sentence such as "I have the urge to buy a jacket, it's two thousand
/// dollars" into an item and a price. Plain rules, no AI: the app shows the result for
/// the user to confirm or fix, so a miss costs one tap.
/// </summary>
public static partial class UrgeParser
{
    public const int MaxItemLength = 120;

    public static (string Item, long? PriceCents) Parse(string transcript)
    {
        var text = transcript.Trim();
        return (ParseItem(text), ParsePriceCents(text));
    }

    // ---- item ------------------------------------------------------------------------

    [GeneratedRegex(
        @"\b(?:buy|get|purchase|order|grab|splurge on)\s+(?:me\s+|myself\s+)?(?:(?:a|an|the|some|new|this|that|these|those|another)\s+)*(?<item>.+?)(?=\s*(?:,|;|\.(?:\s|$)|!|\?|\bfor\b|\bit'?s\b|\bit is\b|\bthat\b|\bwhich\b|\bat\b|\bcosts?\b|\bcosting\b|\bpriced\b|\bworth\b|\$|\b\d|$))",
        RegexOptions.IgnoreCase)]
    private static partial Regex BuyPattern();

    private static string ParseItem(string text)
    {
        var match = BuyPattern().Match(text);
        var item = match.Success ? match.Groups["item"].Value : text;
        item = RemovePrice(item).Trim(' ', ',', '.', '!', '?', '"', '\'');
        if (item.Length == 0) item = text.Trim();
        if (item.Length > MaxItemLength) item = item[..MaxItemLength].TrimEnd();
        return item.Length == 0 ? item : char.ToUpper(item[0], CultureInfo.InvariantCulture) + item[1..];
    }

    private static string RemovePrice(string text) => NumericPrice().Replace(text, "").Trim();

    // ---- price -----------------------------------------------------------------------

    // "$2,000", "2000 dollars", "19.99", "2k", "$1.5k", "3 grand"
    [GeneratedRegex(
        @"(?<dollar>\$)?\s*\b(?<num>\d{1,3}(?:,\d{3})+|\d+)(?:\.(?<cents>\d{1,2}))?\s*(?<unit>k\b|thousand\b|grand\b|hundred\b|million\b)?\s*(?<word>dollars?\b|bucks?\b|usd\b|cad\b)?",
        RegexOptions.IgnoreCase)]
    private static partial Regex NumericPrice();

    private static long? ParsePriceCents(string text)
    {
        foreach (Match m in NumericPrice().Matches(text))
        {
            if (!m.Groups["num"].Success) continue;
            var isMoney = m.Groups["dollar"].Success || m.Groups["word"].Success || m.Groups["unit"].Success;
            var number = decimal.Parse(m.Groups["num"].Value.Replace(",", ""), CultureInfo.InvariantCulture);
            if (m.Groups["cents"].Success)
            {
                var cents = m.Groups["cents"].Value.PadRight(2, '0');
                number += decimal.Parse(cents, CultureInfo.InvariantCulture) / 100m;
            }
            number *= UnitMultiplier(m.Groups["unit"].Value);
            if (isMoney || NumericIsOnlyNumber(text)) return ToCents(number);
        }

        return ParseWordPrice(text);
    }

    // A transcript with exactly one number and no other money words, e.g. "jacket 200".
    private static bool NumericIsOnlyNumber(string text) => NumericPrice().Matches(text).Count(m => m.Groups["num"].Success) == 1;

    private static decimal UnitMultiplier(string unit) => unit.ToLowerInvariant() switch
    {
        "k" or "thousand" or "grand" => 1_000m,
        "hundred" => 100m,
        "million" => 1_000_000m,
        _ => 1m,
    };

    private static long ToCents(decimal dollars) => (long)Math.Round(dollars * 100m, MidpointRounding.AwayFromZero);

    private static readonly Dictionary<string, long> Small = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zero"] = 0, ["a"] = 1, ["an"] = 1, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4,
        ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15,
        ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20,
        ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70,
        ["eighty"] = 80, ["ninety"] = 90,
    };

    private static readonly Dictionary<string, long> Scales = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hundred"] = 100, ["thousand"] = 1_000, ["grand"] = 1_000, ["million"] = 1_000_000,
    };

    [GeneratedRegex(@"[a-z]+", RegexOptions.IgnoreCase)]
    private static partial Regex Words();

    private static readonly HashSet<string> MoneyWords = new(StringComparer.OrdinalIgnoreCase) { "dollar", "dollars", "buck", "bucks" };

    // "two thousand dollars", "fifty bucks", "a hundred and twenty dollars", "three grand"
    private static long? ParseWordPrice(string text)
    {
        var words = Words().Matches(text.Replace('-', ' ')).Select(m => m.Value.ToLowerInvariant()).ToList();

        bool IsNumberWord(int i) => i < words.Count && Small.ContainsKey(words[i]) && !IsArticle(i);
        bool IsArticle(int i) => words[i] is "a" or "an" && !(i + 1 < words.Count && Scales.ContainsKey(words[i + 1]));

        for (var start = 0; start < words.Count; start++)
        {
            if (!IsNumberWord(start)) continue;

            long total = 0, current = 0;
            var i = start;
            var endsInGrand = false;
            while (i < words.Count)
            {
                var w = words[i];
                if (IsNumberWord(i)) current += Small[w];
                else if (Scales.TryGetValue(w, out var scale))
                {
                    if (scale >= 1_000) { total += Math.Max(current, 1) * scale; current = 0; }
                    else current = Math.Max(current, 1) * scale;
                    if (w == "grand") { endsInGrand = true; i++; break; }
                }
                else if (w == "and" && IsNumberWord(i + 1)) { }
                else break;
                i++;
            }

            if (endsInGrand || (i < words.Count && MoneyWords.Contains(words[i])))
                return (total + current) * 100;
        }

        return null;
    }
}
