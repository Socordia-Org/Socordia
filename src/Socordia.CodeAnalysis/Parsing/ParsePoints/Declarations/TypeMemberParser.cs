using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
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

        // An indexer is a `this` function whose body opens with accessors: `{ get ... }` or `{ set ... }`.
        if (signature.Name.Name == "this" && iterator.IsMatch(TokenType.OpenCurly)
            && iterator.Peek(1).Type is TokenType.Get or TokenType.Set)
        {
            return ParseIndexerAccessors(iterator, parser, signature);
        }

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

    // Reads `{ get { ... } set { ... } }` after an indexer signature. Each accessor is optional, but at least one is needed.
    private static AstNode ParseIndexerAccessors(TokenIterator iterator, Parser parser, Signature signature)
    {
        iterator.Match(TokenType.OpenCurly);

        Block? getterBody = null;
        Block? setterBody = null;

        while (iterator.IsMatch(TokenType.Get, TokenType.Set))
        {
            var isGet = iterator.Current.Type == TokenType.Get;
            iterator.NextToken();

            var block = Statement.ParseBlock(parser);
            if (isGet)
            {
                getterBody = block;
            }
            else
            {
                setterBody = block;
            }
        }

        iterator.Match(TokenType.CloseCurly);

        if (getterBody is null && setterBody is null)
        {
            signature.AddError("Indexer needs a get or set accessor");
        }

        // A node can have only one parent, so the signature (index parameters and element type) belongs to one
        // accessor: the getter when present, otherwise the setter. The setter's own signature stays empty.
        FunctionDefinition? getter = null;
        FunctionDefinition? setter = null;

        if (getterBody is not null)
        {
            getter = new FunctionDefinition(signature, false, getterBody);
            setter = setterBody is null ? null : new FunctionDefinition(EmptySignature("set_Item"), false, setterBody);
        }
        else if (setterBody is not null)
        {
            setter = new FunctionDefinition(signature, false, setterBody);
        }

        return new IndexerDeclaration(getter, setter, getter is not null);
    }

    private static Signature EmptySignature(string name)
    {
        return new Signature(new Identifier(name), new SimpleTypeName("none"), [], []);
    }
}