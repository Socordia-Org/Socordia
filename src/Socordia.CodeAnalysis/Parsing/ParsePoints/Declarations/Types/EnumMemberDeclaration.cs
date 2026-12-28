using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public class EnumMemberDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        _ = AttributeParser.TryParse(parser, out var attributes);

        var memberName = parser.ParseIdentifier();
        AstNode value = new EmptyNode();

        if (iterator.ConsumeIfMatch(TokenType.EqualsToken))
        {
            value = Expression.Parse(parser);
        }

        return new EnumMemberDeclaration(memberName, value)
            .WithAttributes(attributes);
    }
}