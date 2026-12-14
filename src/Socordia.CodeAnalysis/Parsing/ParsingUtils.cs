namespace Socordia.CodeAnalysis.Parsing;

public static class ParsingUtils
{
    public static string ToPascalCase(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        // A unit name reaches this point already folded (see NormalizeUnitName); the replacement is the last guard so
        // an emitted type name stays ASCII and another language can name it.
        return (char.ToUpper(name[0]) + name[1..]).Replace('\u00B2', '2').Replace('\u00B3', '3');
    }

    // The superscripts are only a convenience for reading a unit: `m²` and `m2` are the same unit, so a unit name is
    // stored with the digits they stand for.
    public static string NormalizeUnitName(string name) => name.Replace('\u00B2', '2').Replace('\u00B3', '3');

    // Builds the canonical name of a unit expression: km/h -> Km_Per_H, kg*m -> Kg_Times_M, m*m -> M2.
    // Type declarations and unit literals both use this, so the rule lookup finds the same type. A single unit is named
    // too (km -> Km), and the written name stays beside it in `UnitLiteral.WrittenUnit` and `UnitTypeName.WrittenUnit`,
    // because the prefix automation has to read the prefix off it: `mW` and `MW` are different units.
    public static string CompositeUnitName(IReadOnlyList<string> units, IReadOnlyList<string> operators)
    {
        // A chain of multiplications folds the powers of one unit, so `m*m` is `m²` and `m*m*m` is `m³`. That keeps a
        // product equal to the square that is written as `m²`, which is an ordinary unit name.
        if (operators.Count > 0 && operators.All(operatorKind => operatorKind == "*"))
        {
            return MultiplicationName(units);
        }

        var name = ToPascalCase(NormalizeUnitName(units[0]));

        for (var i = 0; i < operators.Count; i++)
        {
            var word = operators[i] == "/" ? "_Per_" : "_Times_";
            name += word + ToPascalCase(NormalizeUnitName(units[i + 1]));
        }

        return name;
    }

    // The product of several units: equal units add their powers (`m*m` -> m2, `m2*m` -> m3), different units keep the
    // `_Times_` form in the order they are written (kg*m*s -> Kg_Times_M_Times_S).
    private static string MultiplicationName(IReadOnlyList<string> units)
    {
        var order = new List<string>();
        var powers = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var unit in units)
        {
            var (name, power) = SplitPower(NormalizeUnitName(unit));

            if (!powers.ContainsKey(name))
            {
                order.Add(name);
            }

            powers[name] = powers.GetValueOrDefault(name) + power;
        }

        return string.Join("_Times_",
            order.Select(name => ToPascalCase(name) + (powers[name] > 1 ? powers[name].ToString() : string.Empty)));
    }

    // `m2` is the square of `m` and `m3` its cube; a name without a trailing number has the power one.
    private static (string Unit, int Power) SplitPower(string unit)
    {
        var start = unit.Length;

        while (start > 0 && char.IsAsciiDigit(unit[start - 1]))
        {
            start--;
        }

        return start == unit.Length ? (unit, 1) : (unit[..start], int.Parse(unit[start..]));
    }

    // The unit expression as it is written: `kW`, `m²/m` or `m*m`. A composite keeps its operators, so the collector
    // can tell that the name stands for a product and not for a declared unit of that name.
    public static string WrittenUnitName(IReadOnlyList<string> units, IReadOnlyList<string> operators)
    {
        var written = units[0];

        for (var i = 0; i < operators.Count; i++)
        {
            written += operators[i] + units[i + 1];
        }

        return written;
    }
}
