using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// `tag name(value: <base type>) where <condition>;`. The contextual keyword `tag` is consumed before this is called,
// so existing code may still use `tag` as an ordinary name.
public sealed class TagDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var name = iterator.Match(TokenType.Identifier);
        var typeParameters = new List<string>();

        if (iterator.ConsumeIfMatch(TokenType.LessThan))
        {
            while (!iterator.IsMatch(TokenType.GreaterThan) && !iterator.AtEnd)
            {
                typeParameters.Add(iterator.Match(TokenType.Identifier).Text);

                if (!iterator.ConsumeIfMatch(TokenType.Comma))
                {
                    break;
                }
            }

            iterator.Match(TokenType.GreaterThan);
        }

        iterator.Match(TokenType.OpenParen);
        var parameter = iterator.Match(TokenType.Identifier);
        iterator.Match(TokenType.Colon);
        var baseType = TypeNameParser.Parse(parser);
        iterator.Match(TokenType.CloseParen);
        iterator.Match(TokenType.Where);
        var condition = Expression.Parse(parser) ?? new EmptyNode();
        iterator.Match(TokenType.Semicolon);

        return new TagDeclaration(name.Text, typeParameters, parameter.Text, baseType, condition);
    }
}
