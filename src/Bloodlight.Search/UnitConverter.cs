using System.Globalization;
using System.Text.RegularExpressions;

namespace Bloodlight.Search;

/// <summary>
/// Fast offline unit converter: e.g. "10 km to mi", "100 c to f", "5 gb to mb", "2.5 kg to lb".
/// </summary>
public static partial class UnitConverter
{
    [GeneratedRegex(@"^\s*(-?\d+(?:\.\d+)?)\s*([a-zA-Z°]+)\s+(?:to|in)\s+([a-zA-Z°]+)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    private static readonly Dictionary<string, (string Group, double ToBase)> Units = new(StringComparer.OrdinalIgnoreCase)
    {
        // Length (base: meter)
        ["m"] = ("len", 1.0), ["meter"] = ("len", 1.0), ["meters"] = ("len", 1.0),
        ["km"] = ("len", 1000.0), ["cm"] = ("len", 0.01), ["mm"] = ("len", 0.001),
        ["mi"] = ("len", 1609.344), ["mile"] = ("len", 1609.344), ["miles"] = ("len", 1609.344),
        ["ft"] = ("len", 0.3048), ["in"] = ("len", 0.0254), ["yd"] = ("len", 0.9144),

        // Weight (base: kilogram)
        ["kg"] = ("wt", 1.0), ["g"] = ("wt", 0.001), ["mg"] = ("wt", 0.000001),
        ["lb"] = ("wt", 0.45359237), ["lbs"] = ("wt", 0.45359237), ["oz"] = ("wt", 0.028349523),

        // Data (base: byte, binary 1024)
        ["b"] = ("data", 1.0), ["kb"] = ("data", 1024.0), ["mb"] = ("data", 1_048_576.0),
        ["gb"] = ("data", 1_073_741_824.0), ["tb"] = ("data", 1_099_511_627_776.0),
    };

    public static bool TryConvert(string input, out string displayResult, out string rawValue)
    {
        displayResult = string.Empty;
        rawValue = string.Empty;
        var m = Pattern().Match(input);
        if (!m.Success) return false;

        if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
            return false;

        var from = m.Groups[2].Value.ToLowerInvariant().TrimStart('°');
        var to = m.Groups[3].Value.ToLowerInvariant().TrimStart('°');

        // Temperature special cases
        if (from is "c" or "f" or "k" && to is "c" or "f" or "k")
        {
            double c = from switch { "c" => val, "f" => (val - 32) * 5 / 9, "k" => val - 273.15, _ => val };
            double res = to switch { "c" => c, "f" => c * 9 / 5 + 32, "k" => c + 273.15, _ => c };
            rawValue = res.ToString("0.####", CultureInfo.InvariantCulture);
            displayResult = $"{rawValue} °{to.ToUpperInvariant()}";
            return true;
        }

        if (!Units.TryGetValue(from, out var f) || !Units.TryGetValue(to, out var t) || f.Group != t.Group)
            return false;

        var converted = val * f.ToBase / t.ToBase;
        rawValue = converted.ToString("0.######", CultureInfo.InvariantCulture);
        displayResult = $"{rawValue} {to.ToUpperInvariant()}";
        return true;
    }
}
