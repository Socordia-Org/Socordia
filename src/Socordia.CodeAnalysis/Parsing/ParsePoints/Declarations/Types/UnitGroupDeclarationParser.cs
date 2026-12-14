using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// Parses `unit_group mass of f64 { g; kg; t; }`. The list must name at least one unit, and the first is the base unit.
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

        return new UnitGroupDeclaration(nameToken.Text, underlying, units);
    }
}
