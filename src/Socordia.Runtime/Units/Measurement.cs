using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Socordia.Core.Units;

/// <summary>A number and the case-sensitive symbol of a unit registered by a Socordia module.</summary>
public sealed record Measurement(double Value, string Symbol)
{
    // The registry must not keep a library's load context alive. A null entry marks a conflict within one assembly.
    private static readonly ConditionalWeakTable<Assembly, Dictionary<string, Type?>> Units = new();
    private static readonly Regex Number = new(@"^[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?");

    /// <summary>Called by a module initializer. Registering the same type again is harmless.</summary>
    public static void Register(string symbol, Type unitType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentNullException.ThrowIfNull(unitType);

        lock (Units)
        {
            var symbols = Units.GetValue(unitType.Assembly, static _ => new(StringComparer.Ordinal));
            if (!symbols.TryAdd(symbol, unitType) && symbols[symbol] != unitType)
                symbols[symbol] = null;
        }
    }

    /// <summary>Reads an invariant number followed by optional whitespace and a registered unit symbol.</summary>
    /// <exception cref="FormatException">The number is missing or non-finite, or the symbol is missing or unknown.</exception>
    /// <exception cref="AmbiguousMatchException">More than one unit has the requested symbol.</exception>
    public static Measurement Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var input = text.Trim();
        var number = Number.Match(input);
        if (!number.Success
            || !double.TryParse(number.ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || !double.IsFinite(value))
            throw new FormatException("Expected a finite number before the unit symbol.");

        var symbol = input[number.Length..].TrimStart();
        if (symbol.Length == 0)
            throw new FormatException("Expected a unit symbol after the number.");

        CheckSymbol(symbol);
        return new Measurement(value, symbol);
    }

    // Report ambiguity when the symbol is used, not by failing the initializer of whichever module loaded last.
    private static void CheckSymbol(string symbol)
    {
        var found = false;
        lock (Units)
        {
            foreach (var entry in Units)
            {
                if (!entry.Value.TryGetValue(symbol, out var unit))
                    continue;

                if (found || unit is null)
                    throw new AmbiguousMatchException($"More than one unit has the symbol '{symbol}'.");
                found = true;
            }
        }

        if (!found)
            throw new FormatException($"Unknown unit symbol '{symbol}'.");
    }

    public override string ToString() => FormattableString.Invariant($"{Value:R} {Symbol}");
}
