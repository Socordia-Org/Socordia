namespace Socordia.CodeAnalysis.Parsing.ParsePoints;

// Reads a unit expression such as `km`, `km/h` or `kg*m/s`. Used for unit types and unit literals,
// so both accept the same grammar and produce the same composite name.
public static class UnitExpressionParser
{
    public static (List<string> units, List<string> operators) Parse(TokenIterator iterator)
    {
        var units = new List<string> { iterator.Match(TokenType.Identifier).Text };
        var operators = new List<string>();

        while (iterator.IsMatch(TokenType.Slash) || iterator.IsMatch(TokenType.Star))
        {
            operators.Add(iterator.NextToken().Text);
            units.Add(iterator.Match(TokenType.Identifier).Text);
        }

        return (units, operators);
    }
}
