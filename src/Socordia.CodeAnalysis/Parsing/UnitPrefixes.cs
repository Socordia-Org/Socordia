namespace Socordia.CodeAnalysis.Parsing;

// A decimal prefix of the metric system. A unit name that starts with the symbol and continues with a known unit of an
// enabled family names a unit of its own: `kW` is Kilo and `W`.
public readonly record struct UnitPrefix(string Symbol, string Name, double Factor);

// The prefixes a unit name may carry, and the words their type names are spelled with. The spelling is what keeps two
// names apart: `mW` is `MilliWatt` and `MW` is `MegaWatt`, while a Pascal-cased raw name would make both `MW`.
public static class UnitPrefixes
{
    // Longest symbol first, so a name is never split at a shorter prefix that starts at the same place.
    public static readonly IReadOnlyList<UnitPrefix> All =
    [
        new("k", "Kilo", 1e3),
        new("M", "Mega", 1e6),
        new("G", "Giga", 1e9),
        new("T", "Tera", 1e12),
        new("m", "Milli", 1e-3),
        new("c", "Centi", 1e-2),
        new("d", "Deci", 1e-1),
        new("n", "Nano", 1e-9),
    ];

    // All symbols are one character today; the order above is kept longest-first for the day one is not.
    private static readonly UnitPrefix[] ByLongestSymbol = [.. All.OrderByDescending(prefix => prefix.Symbol.Length)];

    // The written-out unit a prefixed type is named after. A unit that is not listed keeps a Pascal-cased name, so a
    // library can introduce a unit of its own without teaching the compiler a new word.
    private static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
    {
        ["m"] = "Metre",
        ["g"] = "Gram",
        ["kg"] = "Kilogram",
        ["s"] = "Second",
        ["min"] = "Minute",
        ["h"] = "Hour",
        ["A"] = "Ampere",
        ["Ah"] = "AmpereHour",
        ["V"] = "Volt",
        ["W"] = "Watt",
        ["Wh"] = "WattHour",
        ["J"] = "Joule",
        ["cal"] = "Calorie",
        ["Hz"] = "Hertz",
        ["N"] = "Newton",
        ["Pa"] = "Pascal",
        ["bar"] = "Bar",
        ["ohm"] = "Ohm",
        ["C"] = "Coulomb",
        ["K"] = "Kelvin",
        ["mol"] = "Mole",
        ["l"] = "Litre",
        ["B"] = "Byte",
        ["bit"] = "Bit",
        ["cd"] = "Candela",
    };

    // Splits `kW` into Kilo and `W`. False for a name that carries no prefix or that is only a prefix.
    public static bool TryDecompose(string unitName, out UnitPrefix prefix, out string rest)
    {
        var name = ParsingUtils.NormalizeUnitName(unitName);

        foreach (var candidate in ByLongestSymbol)
        {
            if (name.Length > candidate.Symbol.Length && name.StartsWith(candidate.Symbol, StringComparison.Ordinal))
            {
                prefix = candidate;
                rest = name[candidate.Symbol.Length..];
                return true;
            }
        }

        prefix = default;
        rest = string.Empty;
        return false;
    }

    // The name of the type a prefixed unit stands for: Kilo + Watt is `KiloWatt`.
    public static string PrefixedTypeName(UnitPrefix prefix, string restUnit)
    {
        var unit = Words.TryGetValue(restUnit, out var word) ? word : ParsingUtils.ToPascalCase(restUnit);

        return prefix.Name + unit;
    }
}
