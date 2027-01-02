using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class TypeMemberParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        using var nesting = parser.Nest();

        var errorsBefore = parser.ErrorCount;
        var member = ParseMember(iterator, parser);

        if (parser.ErrorCount > errorsBefore)
        {
            parser.RecoverAfterError();
        }

        return Parser.IsUnnamed(member) ? new EmptyNode() : member;
    }

    private static AstNode ParseMember(TokenIterator iterator, Parser parser)
    {
        var startToken = iterator.Current;

        // A doc comment may stand in front of a member, as it does in front of a top-level declaration.
        _ = DocCommentParser.TryParse(parser, out var docComment);
        _ = AttributeParser.TryParse(parser, out var attributes);
        if (DocCommentParser.TryParse(parser, out var lateDocComment))
        {
            docComment ??= lateDocComment;
        }

        _ = ModifierParser.TryParse(parser, out var modifiers);

        AstNode declaration;

        if (iterator.IsMatch(TokenType.Function))
        {
            declaration = ParseFunction(iterator, parser);
        }
        else if (iterator.IsMatch(TokenType.Constructor))
        {
            declaration = ParseConstructor(iterator, parser);
        }
        else if (iterator.IsMatch(TokenType.Destructor))
        {
            declaration = ParseDestructor(iterator, parser);
        }
        else if (iterator.IsMatch(TokenType.Finalizer))
        {
            declaration = ParseFinalizer(iterator, parser);
        }
        else if (iterator.IsMatch(TokenType.Let))
        {
            declaration = ParseField(iterator, parser);
        }
        else if (iterator.IsMatch(TokenType.Property))
        {
            declaration = ParseProperty(iterator, parser);
        }
        else if (iterator.IsMatch(TokenType.Event))
        {
            declaration = ParseEvent(iterator, parser);
        }
        // A type declared inside a type is nested in it. Its parser reads the keyword as `iterator.Prev`, as at top level.
        else if (iterator.IsMatch(TokenType.Class, TokenType.Struct, TokenType.Enum, TokenType.Interface))
        {
            iterator.NextToken();
            declaration = iterator.Prev.Type switch
            {
                TokenType.Class => ClassDeclarationParser.Parse(iterator, parser),
                TokenType.Struct => StructDeclarationParser.Parse(iterator, parser),
                TokenType.Enum => EnumDeclarationParser.Parse(iterator, parser),
                _ => InterfaceDeclarationParser.Parse(iterator, parser)
            };
        }
        else if (iterator.IsMatch(TokenType.Dollar))
        {
            // A placeholder declaration of a mixin, `$rule(write, i32) { … }`: the expander reads it from the source
            // text and removes it, so the parser only has to keep the declaration parseable. The `$` and the name are
            // consumed here, because the member parser peeks at the token instead of letting the dispatcher consume it.
            iterator.Match(TokenType.Dollar);

            return PlaceholderParserHelpers.Parse(iterator, parser, members: true);
        }
        else
        {
            parser.AddError("Unexpected type member " + iterator.Current.Text);
            iterator.NextToken();

            return new EmptyNode();
        }

        if (declaration is Declaration member)
        {
            member.Attributes.AddRange(attributes);
            member.Modifiers = modifiers;
            member.DocComment = docComment;
        }

        parser.RecordSpan(declaration, startToken);

        return declaration;
    }

    private static AstNode ParseField(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.Let);

        return VariableStatementParser.Parse(iterator, parser);
    }

    // `event Name: <delegate type>;`: a field-backed event of a class. The handler type is a delegate.
    private static AstNode ParseEvent(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.Event);

        var nameToken = ParsingHelpers.Name(iterator);

        iterator.Match(TokenType.Colon);

        var handlerType = TypeNameParser.Parse(parser);

        iterator.Match(TokenType.Semicolon);

        return new EventDeclaration(nameToken.Text, handlerType);
    }

    // `prop Name: <type> { get { ... } set { ... } }`: a property, its accessors become `get_Name` and `set_Name`.
    // Each accessor is optional, but at least one is needed.
    private static AstNode ParseProperty(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.Property);

        var nameToken = ParsingHelpers.Name(iterator);
        var name = nameToken.Text;

        iterator.Match(TokenType.Colon);

        var type = TypeNameParser.Parse(parser);

        var signature = new Signature(new Identifier(name) { Span = (nameToken.Start, nameToken.End) }, type, [], []);

        // `prop Hello: i32 = 42;` is an auto-property with a default value. It takes no accessor block.
        if (iterator.ConsumeIfMatch(TokenType.EqualsToken))
        {
            var initializer = Expression.Parse(parser);
            iterator.Match(TokenType.Semicolon);

            return new PropertyDeclaration(name, signature, initializer);
        }

        // `prop X: i32 => 1;` is a getter whose body is the expression, like a function written with an arrow. The
        // function form uses `->`, so both arrows are accepted here.
        if (iterator.IsMatch(TokenType.GoesTo, TokenType.Arrow))
        {
            iterator.NextToken();

            var expression = Expression.Parse(parser);
            iterator.Match(TokenType.Semicolon);

            var body = new Block([new ReturnStatement(expression)]);

            var arrowGetter = new FunctionDefinition(signature, true, body)
            {
                Span = (nameToken.Start, iterator.Prev.End)
            };

            return new PropertyDeclaration(name, arrowGetter, null);
        }

        iterator.Match(TokenType.OpenCurly);

        Block? getterBody = null;
        Block? setterBody = null;
        var getterMutable = false;
        var setterMutable = false;
        (int Start, int End)? getterSpan = null;
        (int Start, int End)? setterSpan = null;

        // An accessor without a body (`get;`) reads or writes a field the property owns.
        var getterWritten = false;
        var setterWritten = false;

        while (iterator.IsMatch(TokenType.Get, TokenType.Set, TokenType.Mutable))
        {
            var accessorStart = iterator.Current;
            var isMutable = iterator.ConsumeIfMatch(TokenType.Mutable);
            var isGet = iterator.Current.Type == TokenType.Get;
            if (!iterator.IsMatch(TokenType.Get, TokenType.Set))
            {
                parser.AddError("Expected get or set after mut");
                break;
            }

            iterator.NextToken();

            Block? block = null;

            if (iterator.IsMatch(TokenType.OpenCurly))
            {
                block = Statement.ParseBlock(parser);
            }
            else
            {
                iterator.Match(TokenType.Semicolon);
            }

            var accessorSpan = (accessorStart.Start, iterator.Prev.End);
            if (isGet)
            {
                getterBody = block;
                getterWritten = true;
                getterMutable = isMutable;
                getterSpan = accessorSpan;
            }
            else
            {
                setterBody = block;
                setterWritten = true;
                setterMutable = isMutable;
                setterSpan = accessorSpan;
            }
        }

        iterator.Match(TokenType.CloseCurly);

        if (!getterWritten && !setterWritten)
        {
            parser.AddError($"Property '{name}' needs a get or set accessor");
        }

        // A node can have only one parent, so the type belongs to one accessor: the getter when present, otherwise the
        // setter. The getter reads it as its return type; both accessors take no parameters.
        FunctionDefinition? getter = null;
        FunctionDefinition? setter = null;

        if (getterWritten)
        {
            getter = new FunctionDefinition(signature, false, getterBody)
            {
                Span = getterSpan
            };
            if (getterMutable)
            {
                getter.Modifiers = [Modifier.Mutable];
            }

            setter = setterWritten
                ? new FunctionDefinition(EmptySignature("set_" + name), false, setterBody)
                {
                    Span = setterSpan
                }
                : null;
            if (setter is not null && setterMutable)
            {
                setter.Modifiers = [Modifier.Mutable];
            }
        }
        else if (setterWritten)
        {
            setter = new FunctionDefinition(signature, false, setterBody)
            {
                Span = setterSpan
            };
            if (setterMutable)
            {
                setter.Modifiers = [Modifier.Mutable];
            }
        }

        return new PropertyDeclaration(name, getter, setter);
    }

    // `constructor(params) { ... }`: the runtime calls it as the type's .ctor.
    private static AstNode ParseConstructor(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.Constructor);

        var parameters = ParseParameterList(iterator, parser);
        var body = Statement.ParseBlock(parser);

        return new ConstructorDefinition(Signature(".ctor", parameters), false, body);
    }

    // `destructor { ... }`: a real destructor, emitted as a callable method and never run by the collector.
    private static AstNode ParseDestructor(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.Destructor);

        var body = Statement.ParseBlock(parser);

        return new DestructorDefinition(Signature("dtor", []), body);
    }

    // `finalizer { ... }`: emitted as the runtime's Finalize override.
    private static AstNode ParseFinalizer(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.Finalizer);

        var body = Statement.ParseBlock(parser);

        return new FinalizerDefinition(Signature("Finalize", []), body);
    }

    private static List<ParameterDeclaration> ParseParameterList(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.OpenParen);

        return ParameterDeclarationParser.ParseList(parser);
    }

    private static Signature Signature(string name, List<ParameterDeclaration> parameters) =>
        new(new Identifier(name), new SimpleTypeName("none"), parameters, []);

    private static AstNode ParseFunction(TokenIterator iterator, Parser parser)
    {
        iterator.Match(TokenType.Function);

        var signature = SignatureParser.Parse(parser);
        Block? body = null;
        var isExpressionBody = false;

        // An indexer is a `self` function whose body opens with accessors: `{ get ... }` or `{ set ... }`.
        if (signature.Name.Name == "self" && iterator.IsMatch(TokenType.OpenCurly)
            && (iterator.Peek(1).Type is TokenType.Get or TokenType.Set
                || (iterator.Peek(1).Type == TokenType.Mutable
                    && iterator.Peek(2).Type is TokenType.Get or TokenType.Set)))
        {
            return ParseIndexerAccessors(iterator, parser, signature);
        }

        if (iterator.IsMatch(TokenType.OpenCurly))
        {
            body = Statement.ParseBlock(parser);
        }
        else if (iterator.ConsumeIfMatch(TokenType.Arrow) || iterator.ConsumeIfMatch(TokenType.GoesTo))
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
        var getterMutable = false;
        var setterMutable = false;

        while (iterator.IsMatch(TokenType.Get, TokenType.Set, TokenType.Mutable))
        {
            var isMutable = iterator.ConsumeIfMatch(TokenType.Mutable);
            var isGet = iterator.Current.Type == TokenType.Get;
            if (!iterator.IsMatch(TokenType.Get, TokenType.Set))
            {
                parser.AddError("Expected get or set after mut");
                break;
            }

            iterator.NextToken();

            var block = Statement.ParseBlock(parser);
            if (isGet)
            {
                getterBody = block;
                getterMutable = isMutable;
            }
            else
            {
                setterBody = block;
                setterMutable = isMutable;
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
            if (getterMutable)
            {
                getter.Modifiers = [Modifier.Mutable];
            }

            setter = setterBody is null ? null : new FunctionDefinition(EmptySignature("set_Item"), false, setterBody);
            if (setter is not null && setterMutable)
            {
                setter.Modifiers = [Modifier.Mutable];
            }
        }
        else if (setterBody is not null)
        {
            setter = new FunctionDefinition(signature, false, setterBody);
            if (setterMutable)
            {
                setter.Modifiers = [Modifier.Mutable];
            }
        }

        return new IndexerDeclaration(getter, setter, getter is not null);
    }

    private static Signature EmptySignature(string name)
    {
        return new Signature(new Identifier(name), new SimpleTypeName("none"), [], []);
    }
}