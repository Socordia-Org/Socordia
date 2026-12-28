using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;

public sealed class GroupOrTupleExpressionParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var names = new List<string?>();
        var exprs = ParsingHelpers.ParseSeperated(parser, TokenType.CloseParen,
            p => ParseElement(p, names));

        if (exprs.Count == 1)
        {
            return exprs[0];
        }

        var tuple = (TupleLiteral)SyntaxTree.Tuple(exprs);
        CheckDuplicateNames(names, parser);
        tuple.ElementNames.AddRange(names);
        return tuple;
    }

    // `name: value` names an element; a plain expression is positional. The name is recognised by the identifier followed
    // by `:`, which no expression starts with, so it is unambiguous.
    private static AstNode ParseElement(Parser parser, List<string?> names)
    {
        var iterator = parser.Iterator;
        if (iterator.IsMatch(TokenType.Identifier) && iterator.Peek(1).Type == TokenType.Colon)
        {
            names.Add(iterator.NextToken().Text);
            iterator.NextToken();
        }
        else
        {
            names.Add(null);
        }

        return Expression.Parse(parser);
    }

    private static void CheckDuplicateNames(List<string?> names, Parser parser)
    {
        var seen = new HashSet<string>();
        foreach (var name in names.OfType<string>())
        {
            if (!seen.Add(name))
            {
                parser.AddError($"Tuple element name '{name}' is used more than once");
            }
        }
    }
}