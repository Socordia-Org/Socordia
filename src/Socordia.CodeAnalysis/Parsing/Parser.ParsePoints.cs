using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing.ParsePoints;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions.Match;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements.Loops;

namespace Socordia.CodeAnalysis.Parsing;

public sealed partial class Parser
{
    public readonly ParsePointCollection DeclarationParsePoints = new();
    public readonly ParsePointCollection ExpressionParsePoints = new();
    public readonly ParsePointCollection StatementParsePoints = new();

    public void InitParsePoints()
    {
        AddDeclarationParsePoint<ImportStatementParser>(TokenType.Import);
        AddDeclarationParsePoint<ModuleDeclarationParser>(TokenType.Module);
        AddDeclarationParsePoint<TypeAliasDeclarationParser>(TokenType.Using);

        AddDeclarationParsePoint<EnumDeclarationParser>(TokenType.Enum);
        AddDeclarationParsePoint<StructDeclarationParser>(TokenType.Struct);
        AddDeclarationParsePoint<ClassDeclarationParser>(TokenType.Class);
        AddDeclarationParsePoint<InterfaceDeclarationParser>(TokenType.Interface);
        AddDeclarationParsePoint<DelegateDeclarationParser>(TokenType.Delegate);
        AddDeclarationParsePoint<UnionDeclarationParser>(TokenType.Union);
        AddDeclarationParsePoint<UnitDeclarationParser>(TokenType.Unit);
        AddDeclarationParsePoint<UnitGroupDeclarationParser>(TokenType.UnitGroup);

        AddDeclarationParsePoint<FunctionDefinitionParser>(TokenType.Function);
        AddDeclarationParsePoint<RulesForDeclarationParser>(TokenType.Rules);
        AddDeclarationParsePoint<VariableStatementParser>(TokenType.Let);

        AddDeclarationParsePoint<MacroDeclarationParser>(TokenType.Macro);
        AddDeclarationParsePoint<MixinDeclarationParser>(TokenType.Mixin);
        /*  AddDeclarationParsePoint<ConstructorDeclarationParser>(TokenType.Constructor);
          AddDeclarationParsePoint<DestructorDeclaration>(TokenType.Destructor);
          */
        AddDeclarationParsePoint<ImplementationDeclarationParser>(TokenType.Implement);
        AddDeclarationParsePoint<BitFieldDeclarationParser>(TokenType.Bitfield);
        AddDeclarationParsePoint<NominalTypeDeclarationParser>(TokenType.Nominal);
        // AddDeclarationParsePoint<MacroBlockDeclaration>(TokenType.Identifier);

        AddExpressionParsePoint<IdentifierParser>(TokenType.Identifier);
        AddExpressionParsePoint<GroupOrTupleExpressionParser>(TokenType.OpenParen);
        AddExpressionParsePoint<DefaultExpressionParser>(TokenType.Default);
        AddExpressionParsePoint<SizeOfExpressionParser>(TokenType.SizeOf);
        AddExpressionParsePoint<StackAllocExpressionParser>(TokenType.StackAlloc);
        AddExpressionParsePoint<TypeOfExpressionParser>(TokenType.TypeOf);
        AddExpressionParsePoint<NoneExpressionParser>(TokenType.None);
        AddExpressionParsePoint<InitializerListExpression>(TokenType.OpenSquare);
        AddExpressionParsePoint<MatchExpressionParser>(TokenType.Match);

        AddStatementParsePoint<ThrowStatementParser>(TokenType.Throw);
        AddStatementParsePoint<RaiseStatementParser>(TokenType.Raise);
        AddStatementParsePoint<BreakStatementParser>(TokenType.Break);
        AddStatementParsePoint<ContinueStatementParser>(TokenType.Continue);
        AddStatementParsePoint<ReturnStatementParser>(TokenType.Return);
        AddStatementParsePoint<IlStatementParser>(TokenType.Il);
        AddStatementParsePoint<YieldStatementParser>(TokenType.Yield);
        AddExpressionParsePoint<IlStatementParser>(TokenType.Il);
        AddStatementParsePoint<LetStatementParser>(TokenType.Let);
        AddStatementParsePoint<UsingDeclarationParser>(TokenType.Using);
        AddStatementParsePoint<MatchStatementParser>(TokenType.Match);
        AddStatementParsePoint<IfStatementParser>(TokenType.If);
        AddStatementParsePoint<WhileStatementParser>(TokenType.While);
        AddStatementParsePoint<FixedStatementParser>(TokenType.Fixed);
        AddStatementParsePoint<DoWhileStatementParser>(TokenType.Do);
        AddStatementParsePoint<TryStatementParser>(TokenType.Try);
        AddStatementParsePoint<ForStatement>(TokenType.For);
        AddStatementParsePoint<PlaceholderStatementParser>(TokenType.Dollar);
        //AddStatementParsePoint<MacroBlockStatement>(TokenType.Identifier);
    }

    public void AddDeclarationParsePoint<T>(TokenType type)
        where T : IParsePoint
    {
        DeclarationParsePoints.Add(type, T.Parse);
    }

    public void AddExpressionParsePoint<T>(TokenType type)
        where T : IParsePoint
    {
        ExpressionParsePoints.Add(type, T.Parse);
    }

    public void AddStatementParsePoint<T>(TokenType type)
        where T : IParsePoint
    {
        StatementParsePoints.Add(type, T.Parse);
    }

    public List<Declaration> InvokeDeclarationParsePoints(TokenType terminator = TokenType.EOF,
        ParsePointCollection parsePoints = null, List<Declaration>? declarations = null)
    {
        if (parsePoints == null)
        {
            parsePoints = DeclarationParsePoints;
        }

        declarations ??= [];

        // An unterminated body leaves the end of the file as the current token, where a further round would never
        // consume anything.
        while (Iterator.Current.Type != terminator && !Iterator.AtEnd)
        {
            SkipDanglingDocComment();
            if (Iterator.Current.Type == terminator || Iterator.AtEnd)
            {
                break;
            }

            var start = Iterator.Position;
            var depth = Depth;
            try
            {
                ParseDeclaration(parsePoints, declarations);
            }
            catch (NestingTooDeepException e)
            {
                Depth = depth;
                Iterator.Position = start;
                AddError(e.Message);
                SkipDeclaration();
            }
        }
        return declarations;
    }

    private void ParseDeclaration(ParsePointCollection parsePoints, List<Declaration> declarations)
    {
        using var nesting = Nest();

        _ = DocCommentParser.TryParse(this, out var docComment);
        _ = AttributeParser.TryParse(this, out var attributes);
        // The comment may also stand between the attributes and the declaration.
        if (DocCommentParser.TryParse(this, out var lateDocComment))
        {
            docComment ??= lateDocComment;
        }

        _ = ModifierParser.TryParse(this, out var modifiers);

        var start = Iterator.Current;
        var errorsBefore = Messages.Count;
        var allErrorsBefore = ErrorCount;
        var node = (Declaration?)InvokeParsePoint(parsePoints);

        // A declaration that failed is skipped to the next boundary, so its tokens do not give more errors.
        if (Messages.Count > errorsBefore)
        {
            RecoverAfterError();
        }

        // No parse point accepted the token; it was skipped, so the loop always advances.
        if (node == null || IsUnnamed(node))
        {
            return;
        }

        if (IsTooDeep(node))
        {
            AddError(new NestingTooDeepException(_options.MaxTreeDepth).Message,
                Document.SafePosition(start.Start, start.Text.Length, start.Line, start.Column));
            return;
        }

        node.HasParseErrors = ErrorCount > allErrorsBefore;
        node.Attributes.AddRange(attributes);
        node.DocComment = docComment;
        node.Modifiers = modifiers;
        declarations.Add(node);
    }

    // A doc comment with no declaration after it documents nothing, so it is ignored like any other comment.
    internal void SkipDanglingDocComment()
    {
        if (Iterator.IsMatch(TokenType.DocComment)
            && Iterator.Peek(1).Type is TokenType.CloseCurly or TokenType.EOF)
        {
            Iterator.NextToken();
        }
    }

    // Skips the doc comments at a place where no declaration can follow, such as between statements.
    internal void SkipDocComments()
    {
        while (Iterator.ConsumeIfMatch(TokenType.DocComment))
        {
        }
    }

    public AstNode? InvokeParsePoint(ParsePointCollection parsePoints)
    {
        var type = Iterator.Current.Type;
        var oldPos = Iterator.Position;

        // `tag` is a contextual keyword: a declaration starting with it is a tag declaration, while `tag` stays usable
        // as a parameter, field or variable name.
        if (ReferenceEquals(parsePoints, DeclarationParsePoints) && type == TokenType.Identifier
            && Iterator.Current.Text == "tag")
        {
            var tagStart = Iterator.Current;
            Iterator.NextToken();
            var tagDeclaration = TagDeclarationParser.Parse(Iterator, this);
            RecordSpan(tagDeclaration, tagStart);
            return tagDeclaration;
        }

        if (parsePoints.ContainsKey(type))
        {
            var startToken = Iterator.Current;
            Iterator.NextToken();

            var node = parsePoints[type](Iterator, this);
            RecordSpan(node, startToken);

            return node;
        }

        // The error belongs to the token that cannot start the construct, so it is placed on that token and not on the
        // start of the declaration.
        var pos = Document.SafePosition(Iterator.Position,
            Iterator.Current.Text.Length, Iterator.Current.Line, Iterator.Current.Column);

        AddError("Unexpected Expression " + Iterator.Current.Text, pos);

        Iterator.NextToken();

        return default;
    }

    public AstNode InvokeStatementParsePoint()
    {
        using var nesting = Nest();
        var type = Iterator.Current.Type;

        if (StatementParsePoints.ContainsKey(type))
        {
            var startToken = Iterator.Current;
            Iterator.NextToken();

            var statement = StatementParsePoints[type](Iterator, this);
            RecordSpan(statement, startToken);

            // Incomplete input can produce no node at all; the block still needs a placeholder.
            return statement ?? new EmptyNode();
        }

        // `await for`: a loop over an asynchronous sequence. Only `await` followed by `for` takes this path, so any other
        // `await` is still an expression.
        if (AwaitForParser.IsAwaitFor(Iterator))
        {
            var awaitStart = Iterator.Current;
            var awaitLoop = AwaitForParser.Parse(Iterator, this);
            RecordSpan(awaitLoop, awaitStart);

            return awaitLoop;
        }

        // name: while / do / for. Checked before the expression fallback, so the name is not read as an expression.
        if (LabeledLoopParser.IsLabel(Iterator))
        {
            var labelStart = Iterator.Current;
            var labeled = LabeledLoopParser.Parse(Iterator, this);
            RecordSpan(labeled, labelStart);

            return labeled;
        }

        var startExpression = Iterator.Current;
        var expression = ExpressionStatementParser.Parse(Iterator, this);
        RecordSpan(expression, startExpression);

        return expression ?? new EmptyNode();
    }

    // Sets the node's span from its first token to the last consumed token. A node that already has a span keeps it.
    // Incomplete input can produce no node, so a null node is accepted and left alone.
    internal void RecordSpan(AstNode? node, Token startToken)
    {
        if (node is null || node.Span is not null || Iterator.Position == 0)
        {
            return;
        }

        var lastToken = Iterator.Prev;
        node.Span = (startToken.Start, lastToken.End);
    }
}
