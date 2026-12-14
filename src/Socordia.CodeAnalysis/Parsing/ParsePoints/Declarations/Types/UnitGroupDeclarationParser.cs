using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// Parses `unit_group mass of f64 { g; kg; t; }` and `unit_group mass of f64 { g; kg; } prefixed`. The list must
// name at least one unit, and the first is the base unit. `prefixed` is a contextual word after the list, so it stays
// usable as an ordinary name elsewhere.
public class UnitGroupDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var nameToken = iterator.Match(TokenType.Identifier);

        iterator.Match(TokenType.Of);

        var underlying = iterator.Match(TokenType.Identifier).Text;

        iterator.Match(TokenType.OpenCurly);

        var units = new List<string>();
        while (!iterator.IsMatch(TokenType.CloseCurly) && !iterator.IsMatch(TokenType.EOF))
        {
            units.Add(ParsingUtils.NormalizeUnitName(iterator.Match(TokenType.Identifier).Text));
            iterator.Match(TokenType.Semicolon);
        }

        iterator.Match(TokenType.CloseCurly);

        // `prefixed` switches the prefix automation on for the units of this group.
        var prefixed = false;
        if (iterator.IsMatch(TokenType.Identifier) && iterator.Current.Text == "prefixed")
        {
            iterator.NextToken();
            prefixed = true;
        }

        return new UnitGroupDeclaration(nameToken.Text, underlying, units, prefixed);
    }
}
