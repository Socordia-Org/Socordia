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

    // Builds the canonical name of a composite unit, e.g. km/h -> Km_Per_H and kg*m -> Kg_Times_M.
    // Type declarations and unit literals both use this, so the rule lookup finds the same type.
    public static string CompositeUnitName(IReadOnlyList<string> units, IReadOnlyList<string> operators)
    {
        var name = ToPascalCase(NormalizeUnitName(units[0]));

        for (var i = 0; i < operators.Count; i++)
        {
            var word = operators[i] == "/" ? "_Per_" : "_Times_";
            name += word + ToPascalCase(NormalizeUnitName(units[i + 1]));
        }

        return name;
    }
}