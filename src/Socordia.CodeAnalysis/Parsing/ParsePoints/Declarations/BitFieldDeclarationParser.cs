using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class BitFieldDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var nameToken = iterator.Match(TokenType.Identifier);
        iterator.Match(TokenType.OpenCurly);

        var members = ParsingHelpers.ParseSeperated(parser, TokenType.CloseCurly, ParseMember);

        return new BitFieldDeclaration(nameToken.Text, members.Cast<AstNode>().ToList());
    }

    private static BitFieldMemberDeclaration ParseMember(Parser parser)
    {
        var nameToken = parser.Iterator.Match(TokenType.Identifier);
        parser.Iterator.Match(TokenType.EqualsToken);

        var value = Expression.Parse(parser);

        if (value is not LiteralNode)
        {
            parser.AddError("Bitfield values must be literals");
        }

        return new BitFieldMemberDeclaration(nameToken.Text, value);
    }
}
