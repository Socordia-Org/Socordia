using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class TypeMemberParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        _ = AnnotationParser.TryParse(parser, out var annotations);
        _ = ModifierParser.TryParse(parser, out var modifiers);

        AstNode declaration;

        if (iterator.IsMatch(TokenType.Function))
        {
            declaration = ParseFunction(iterator, parser);
        }
        else if (iterator.IsMatch(TokenType.Let))
        {
            declaration = ParseField(iterator, parser);
        }
        else
        {
            parser.AddError("Unexpected type member " + iterator.Current.Text);
            iterator.NextToken();

            return new EmptyNode();
        }

        if (declaration is Declaration member)
        {
            member.Annotations.AddRange(annotations);
            member.Modifiers = modifiers;
        }

        return declaration;
    }

    private static AstNode ParseField(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.Let);

        return VariableStatementParser.Parse(iterator, parser);
    }

    private static AstNode ParseFunction(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.Function);

        var signature = SignatureParser.Parse(parser);
        Block? body = null;
        var isExpressionBody = false;

        if (iterator.IsMatch(TokenType.OpenCurly))
        {
            body = Statement.ParseBlock(parser);
        }
        else if (iterator.ConsumeIfMatch(TokenType.Arrow))
        {
            body = new Block([new ReturnStatement(Expression.Parse(parser))]);
            iterator.Match(TokenType.Semicolon);
            isExpressionBody = true;
        }
        else
        {
            iterator.Match(TokenType.Semicolon);
        }

        return new FunctionDefinition(signature, isExpressionBody, body);
    }
}