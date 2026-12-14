namespace Socordia.CodeAnalysis.Parsing;

public static class ParsingUtils
{
    public static string ToPascalCase(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        // A unit may be written with a superscript (`m²`, `m³`). The type that carries the unit keeps an ASCII name so
        // that other languages can name it: `M2`, `M3`.
        return (char.ToUpper(name[0]) + name[1..]).Replace('\u00B2', '2').Replace('\u00B3', '3');
    }

    // Builds the canonical name of a composite unit, e.g. km/h -> Km_Per_H and kg*m -> Kg_Times_M.
    // Type declarations and unit literals both use this, so the rule lookup finds the same type.
    public static string CompositeUnitName(IReadOnlyList<string> units, IReadOnlyList<string> operators)
    {
        var name = ToPascalCase(units[0]);

        for (var i = 0; i < operators.Count; i++)
        {
            var word = operators[i] == "/" ? "_Per_" : "_Times_";
            name += word + ToPascalCase(units[i + 1]);
        }

        return name;
    }
}