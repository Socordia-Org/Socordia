using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// rules for <unit> { to <src>(x: <dst>): <src> { ... }  from <src>(x: <src>): <dst> { ... } }
public sealed class RulesForDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.For);
        var target = TypeNameParser.Parse(parser);

        iterator.Match(TokenType.OpenCurly);

        var rules = new List<ConversionRule>();
        while (!iterator.IsMatch(TokenType.CloseCurly) && !iterator.AtEnd)
        {
            if (!iterator.IsMatch(TokenType.To) && !iterator.IsMatch(TokenType.From))
            {
                iterator.Match(TokenType.To);
                break;
            }

            var isTo = iterator.IsMatch(TokenType.To);
            iterator.NextToken();

            var signature = SignatureParser.Parse(parser);

            // A rule is named after the unit it converts to, so the name is a unit name: `to cm²` is the rule `to cm2`.
            signature.Name.Name = ParsingUtils.NormalizeUnitName(signature.Name.Name);

            var body = Statement.ParseBlock(parser);
            rules.Add(new ConversionRule(isTo, signature, body));
        }

        iterator.Match(TokenType.CloseCurly);

        return new RulesDeclaration(target, rules);
    }
}