using Cilica.AsmIO;
using MrKWatkins.Ast.Position;
using System.Text;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.Parsing.ParsePoints;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;
using LiteralNode = Socordia.CodeAnalysis.AST.Literals.LiteralNode;

namespace Socordia.CodeAnalysis.Parsing;

public sealed partial class Parser
{
    private readonly Dictionary<string, PrimType> _literals = new()
    {
        { "ub", PrimType.Byte },
        { "us", PrimType.UInt16 },
        { "u", PrimType.UInt32 },
        { "ui", PrimType.UInt32 },
        { "ul", PrimType.UInt64 },
        { "b", PrimType.SByte },
        { "s", PrimType.Int16 },
        { "l", PrimType.Int64 },
        { "f", PrimType.Single },
        { "d", PrimType.Double }
    };

    public void AddError(string message, TextFilePosition range)
    {
        Messages.Add(Message.Error(message, range));
    }

    public void AddError(string message)
    {
        Messages.Add(Message.Error(message,
            Document.SafePosition(Iterator.Current.Start, Iterator.Current.Text.Length,
                Iterator.Current.Line, Iterator.Current.Column)));
    }

    // Skips the tokens of a construct that could not be read, up to a boundary where parsing can continue: after a
    // `;` or `}`, or in front of a token that starts a declaration or a statement. Errors that the skipped tokens would
    // give are not reported, because they follow from the one that was. Brace depth keeps a nested block whole.
    public void SkipToRecoveryPoint()
    {
        var depth = 0;

        while (!Iterator.AtEnd)
        {
            var type = Iterator.Current.Type;

            if (type == TokenType.OpenCurly)
            {
                depth++;
            }
            else if (type == TokenType.CloseCurly)
            {
                if (depth == 0)
                {
                    return;
                }

                depth--;

                if (depth == 0)
                {
                    Iterator.NextToken();
                    return;
                }
            }
            else if (depth == 0 && type == TokenType.Semicolon)
            {
                Iterator.NextToken();
                return;
            }
            else if (depth == 0 && RecoveryKeywords.Contains(type))
            {
                return;
            }

            Iterator.NextToken();
        }
    }

    // Keywords that start a declaration or a statement, so a skipped construct ends in front of them.
    private static readonly HashSet<TokenType> RecoveryKeywords =
    [
        TokenType.Function, TokenType.Let, TokenType.Class, TokenType.Struct, TokenType.Union, TokenType.Enum,
        TokenType.Mixin, TokenType.Implement, TokenType.Import, TokenType.Module, TokenType.Return,
        TokenType.For, TokenType.While, TokenType.If, TokenType.Match, TokenType.Property, TokenType.Public,
        TokenType.Private, TokenType.Internal, TokenType.Constructor, TokenType.Destructor, TokenType.Finalizer,
        TokenType.Event
    ];

    public Identifier ParseIdentifier()
    {
        var id = Iterator.Match(TokenType.Identifier);

        return new Identifier(id.Text) { Span = (id.Start, id.End) };
    }

    internal AstNode? ParsePrimary(ParsePointCollection? parsePoints = null)
    {
        parsePoints ??= ExpressionParsePoints;
        var startToken = Iterator.Current;

        if (Iterator.IsMatch(TokenType.Identifier) && Iterator.Current.Text == "match_node"
            && Iterator.Peek(1).Type == TokenType.OpenParen)
        {
            return MatchParser.ParseNodeExpression(Iterator, this);
        }

        var node = Iterator.Current.Type switch
        {
            TokenType.StringLiteral => ParseString(),
            TokenType.CharLiteral => ParseChar(),
            TokenType.Number => ParseNumber(),
            TokenType.HexNumber => ParseHexNumber(),
            TokenType.BinNumber => ParseBinNumber(),
            TokenType.TrueLiteral => ParseBooleanLiteral(true),
            TokenType.FalseLiteral => ParseBooleanLiteral(false),
            TokenType.OpenSquare => ParseArrayLiteral(),
            TokenType.Hash => ParseMacroCall(),
            TokenType.Dollar => ParsePlaceholder(),
            TokenType.LessThan when Iterator.Peek(1).Type == TokenType.OpenSquare => ParseQuasiQuote(),
            TokenType.From => ParseQuery(),
            // `_` is the discard: `_ = value;` evaluates the value and drops it. It reads as an identifier here, so
            // the assignment parses like any other.
            TokenType.Underscore => ParseDiscard(),
            TokenType.Super => ParseSuper(),
            TokenType.Self => ParseSelf(),
            TokenType.OpenParen when LambdaExpressionParser.IsLambdaStart(Iterator) => ParseLambda(isStatic: false),
            TokenType.Static when Iterator.Peek(1).Type == TokenType.OpenParen => ParseStaticLambda(),
            _ => InvokeExpressionParsePoint(parsePoints)
        };

        // A primary built by a parse point has no position of its own, so it takes the text it was read from. Without
        // one the editor has to search the enclosing span for the name, and that search can land on another occurrence.
        if (node is not null && node.Span is null && Iterator.Prev.End >= startToken.Start)
            node.Span = (startToken.Start, Iterator.Prev.End);

        return node;
    }

    private AstNode ParseLambda(bool isStatic)
    {
        return LambdaExpressionParser.Parse(Iterator, this, isStatic);
    }

    private AstNode ParseStaticLambda()
    {
        Iterator.Match(TokenType.Static);

        return ParseLambda(isStatic: true);
    }

    // `from name in source [where predicate] select result`. The source and the predicate end where the next clause
    // starts, because `where` and `select` are keywords and do not continue an expression.
    private AstNode ParseQuery()
    {
        var fromToken = Iterator.Match(TokenType.From);
        var variable = ParsingHelpers.Name(Iterator).Text;

        // `from n: i32 in numbers` names the type of the variable. Without it the type is taken from the source.
        TypeName? variableType = null;
        if (Iterator.ConsumeIfMatch(TokenType.Colon))
        {
            variableType = TypeNameParser.Parse(this);
        }

        // `from item at index in items` also binds the zero-based position of each element. `at` is contextual, so it is
        // the index marker only when a name and then `in` follow it.
        string? indexVariable = null;
        if (IsContextualWord("at") && Iterator.Peek(1).Type == TokenType.Identifier)
        {
            Iterator.NextToken();
            indexVariable = ParsingHelpers.Name(Iterator).Text;
        }

        Iterator.Match(TokenType.In);

        var source = Expression.Parse(this);

        var clauses = ParseClauses();

        var query = new QueryExpression(variable, variableType, source, clauses.Lets, clauses.Predicates, clauses.Result,
            clauses.Orderings, clauses.Joins, clauses.DistinctKey, clauses.Paging, indexVariable, clauses.NestedFroms,
            clauses.Reverse)
        {
            Span = (fromToken.Start, Iterator.Prev.End)
        };

        // `select r into name` continues the query over its result: the clauses after it see only `name`, as the
        // query starts a new scope. The continuation is a query whose source is the query so far.
        if (!Iterator.ConsumeIfMatch(TokenType.Into))
        {
            return query;
        }

        var intoToken = ParsingHelpers.Name(Iterator);
        var intoName = new Identifier(intoToken.Text) { Span = (intoToken.Start, intoToken.End) };

        return ParseContinuation(fromToken.Start, query, intoName);
    }

    // The clauses between the source and the result, in the order they are lowered: lets, joins, where, distinct by, orderby,
    // skip and take, then the result. Both a query and a continuation read them this way.
    private QueryClauses ParseClauses()
    {
        // `let name = value` clauses bind a name for the clauses after them. Each value is an expression.
        var lets = new List<LetClause>();
        while (Iterator.ConsumeIfMatch(TokenType.Let))
        {
            var nameToken = ParsingHelpers.Name(Iterator);
            var letName = new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) };
            Iterator.Match(TokenType.EqualsToken);
            lets.Add(new LetClause(letName, Expression.Parse(this)));
        }

        var joins = ParseJoins();

        // `from name in source` after the first one pairs each element with the elements of its source, as SelectMany does.
        var nestedFroms = new List<NestedFromClause>();
        while (Iterator.ConsumeIfMatch(TokenType.From))
        {
            var nameToken = ParsingHelpers.Name(Iterator);
            var variable = new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) };
            Iterator.Match(TokenType.In);
            nestedFroms.Add(new NestedFromClause(variable, Expression.Parse(this)));
        }

        // Each `where` is a filter stage, in the order written. Each predicate is an expression.
        var predicates = new List<AstNode>();
        while (Iterator.ConsumeIfMatch(TokenType.Where))
        {
            predicates.Add(Expression.Parse(this));
        }

        var distinctKey = ParseDistinct();
        var orderings = ParseOrderings();
        var paging = ParsePagingClauses();
        var reverse = ParseReverse();
        var result = ParseQueryResult();

        return new QueryClauses
        {
            Lets = lets,
            Joins = joins,
            NestedFroms = nestedFroms,
            Predicates = predicates,
            DistinctKey = distinctKey,
            Orderings = orderings,
            Paging = paging,
            Reverse = reverse,
            Result = result
        };
    }

    // The result of a query: `select value`, or `group element by key`. `group` is a contextual word, so it stays an
    // ordinary name unless a `by` follows the element.
    private AstNode ParseQueryResult()
    {
        // `aggregate sum`, `count`, `min`, `max` and `average` end the query with a single value. `aggregate` is contextual, so
        // it is the result marker only when one of those words follows it.
        if (IsContextualWord("aggregate") && Iterator.Peek(1).Type == TokenType.Identifier
            && Iterator.Peek(1).Text is "sum" or "count" or "min" or "max" or "average" or "first" or "last")
        {
            var aggregateToken = Iterator.NextToken();
            var kind = Iterator.NextToken().Text switch
            {
                "sum" => AggregateKind.Sum,
                "count" => AggregateKind.Count,
                "min" => AggregateKind.Min,
                "max" => AggregateKind.Max,
                "first" => AggregateKind.First,
                "last" => AggregateKind.Last,
                _ => AggregateKind.Average
            };
            return new AggregateClause(kind) { Span = (aggregateToken.Start, Iterator.Prev.End) };
        }

        // `any? predicate` ends the query with whether some result satisfies the predicate. `any` is contextual, so it is the
        // result marker only when a `?` follows it directly.
        if (IsContextualWord("any") && Iterator.Peek(1).Type == TokenType.Questionmark)
        {
            var anyToken = Iterator.NextToken();
            Iterator.NextToken();
            var predicate = Expression.Parse(this);
            return new AggregateClause(AggregateKind.Any, predicate) { Span = (anyToken.Start, Iterator.Prev.End) };
        }

        // `all? predicate` ends the query with whether every result satisfies the predicate, as All(predicate) does. Like
        // `any?`, `all` is the result marker only when a `?` follows it directly.
        if (IsContextualWord("all") && Iterator.Peek(1).Type == TokenType.Questionmark)
        {
            var allToken = Iterator.NextToken();
            Iterator.NextToken();
            var predicate = Expression.Parse(this);
            return new AggregateClause(AggregateKind.All, predicate) { Span = (allToken.Start, Iterator.Prev.End) };
        }

        // `contains? value` ends the query with whether the results hold the value. `contains` is contextual: it is the result
        // marker only when a `?` follows it directly, so a variable called `contains` keeps working.
        if (IsContextualWord("contains") && Iterator.Peek(1).Type == TokenType.Questionmark)
        {
            var containsToken = Iterator.NextToken();
            Iterator.NextToken();
            var value = Expression.Parse(this);
            return new AggregateClause(AggregateKind.Contains, value) { Span = (containsToken.Start, Iterator.Prev.End) };
        }
        // `collect name` or `collect mut name` ends the query by materialising its results. `collect` is contextual, so it is
        // the result marker only when a name follows it. `mut` is a keyword, so `collect mut array` reads it as a prefix.
        var collectIsMutable = Iterator.Peek(1).Type == TokenType.Mutable;
        var collectNameOffset = collectIsMutable ? 2 : 1;
        if (IsContextualWord("collect") && Iterator.Peek(collectNameOffset).Type is TokenType.Identifier or TokenType.Set)
        {
            var collectToken = Iterator.NextToken();
            var kind = collectIsMutable ? "mut " : "";
            if (collectIsMutable)
            {
                Iterator.NextToken();
            }

            kind += Iterator.Current.Text;

            // The standard forms retain their historical spelling and lowering. A non-standard name is a type name,
            // including its generic arguments, and is parsed with the ordinary type-name grammar.
            if (kind is "list" or "array" or "mut array" or "set")
            {
                Iterator.NextToken();
                return new CollectClause(kind) { Span = (collectToken.Start, Iterator.Prev.End) };
            }

            if (kind == "dict")
            {
                Iterator.NextToken();
                var pair = Expression.Parse(this);
                return new CollectClause(kind, pair) { Span = (collectToken.Start, Iterator.Prev.End) };
            }

            if (collectIsMutable)
            {
                AddError("Only 'collect mut array' is a supported mutable collection form");
                Iterator.NextToken();
                return new CollectClause(kind) { Span = (collectToken.Start, Iterator.Prev.End) };
            }

            var type = TypeNameParser.Parse(this);
            return new CollectClause(type.ToString(), type: type) { Span = (collectToken.Start, Iterator.Prev.End) };
        }

        // `chunk size` ends the query with arrays of at most `size` elements. `chunk` is contextual, so it is the result
        // marker only when a size follows it, and not when it is a plain name used in an expression.
        if (IsContextualWord("chunk") && Iterator.Peek(1).Type is TokenType.Number)
        {
            var chunkToken = Iterator.NextToken();
            var size = Expression.Parse(this);
            return new ChunkClause(size) { Span = (chunkToken.Start, Iterator.Prev.End) };
        }

        if (!Iterator.IsMatch(TokenType.Identifier) || Iterator.Current.Text != "group")
        {
            Iterator.Match(TokenType.Select);
            return Expression.Parse(this);
        }

        var groupToken = Iterator.NextToken();
        var element = Expression.Parse(this);
        ExpectContextualWord("by");
        var key = Expression.Parse(this);

        return new GroupClause(element, key) { Span = (groupToken.Start, Iterator.Prev.End) };
    }

    // The clauses after `into name`: a query over the query so far that binds `name` to each of its results. It reads the
    // same clauses as a query, so the joins, sorting, distinct and paging work after `into` too.
    private AstNode ParseContinuation(int start, AstNode previous, Identifier name)
    {
        var clauses = ParseClauses();

        var continuation = new QueryExpression(name.Name, null, previous, clauses.Lets, clauses.Predicates, clauses.Result,
            clauses.Orderings, clauses.Joins, clauses.DistinctKey, clauses.Paging, nestedFroms: clauses.NestedFroms,
            reverse: clauses.Reverse)
        {
            Span = (start, Iterator.Prev.End)
        };

        if (!Iterator.ConsumeIfMatch(TokenType.Into))
        {
            return continuation;
        }

        var nextToken = ParsingHelpers.Name(Iterator);
        var nextName = new Identifier(nextToken.Text) { Span = (nextToken.Start, nextToken.End) };

        return ParseContinuation(start, continuation, nextName);
    }

    // `join name in source on outer equals inner [into group]`. `join`, `on`, `equals` and `into` are contextual words: a
    // clause starts only where a join can follow, so `join` stays an ordinary name elsewhere.
    private List<JoinClause> ParseJoins()
    {
        var joins = new List<JoinClause>();
        while (IsContextualWord("join"))
        {
            Iterator.NextToken();
            var nameToken = ParsingHelpers.Name(Iterator);
            var variable = new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) };
            Iterator.Match(TokenType.In);
            var source = Expression.Parse(this);

            ExpectContextualWord("on");
            var outerKey = Expression.Parse(this);
            ExpectContextualWord("equals");
            var innerKey = Expression.Parse(this);

            // `into` is a keyword, so it is matched by its token rather than as a contextual word.
            Identifier? into = null;
            if (Iterator.ConsumeIfMatch(TokenType.Into))
            {
                var intoToken = ParsingHelpers.Name(Iterator);
                into = new Identifier(intoToken.Text) { Span = (intoToken.Start, intoToken.End) };
            }

            joins.Add(new JoinClause(variable, source, outerKey, innerKey, into));
        }

        return joins;
    }

    private bool IsContextualWord(string word) =>
        Iterator.IsMatch(TokenType.Identifier) && Iterator.Current.Text == word;

    private void ExpectContextualWord(string word)
    {
        if (IsContextualWord(word))
        {
            Iterator.NextToken();
            return;
        }

        Iterator.Messages.Add(Message.Error($"Expected '{word}' in a join"));
    }

    // `distinct by key`: keeps the first element of each key, in input order. `distinct` is a contextual word, so it
    // stays an ordinary name unless a `by` follows it.
    private AstNode? ParseDistinct()
    {
        if (!IsContextualWord("distinct") || Iterator.Peek(1).Type != TokenType.Identifier
            || Iterator.Peek(1).Text != "by")
        {
            return null;
        }

        Iterator.NextToken();
        ExpectContextualWord("by");
        return Expression.Parse(this);
    }

    // The `skip count` and `take count` clauses in the order they are written. Each count is an expression. The words are
    // contextual, so they stay ordinary names unless a count follows them.
    private List<PagingClause> ParsePagingClauses()
    {
        var paging = new List<PagingClause>();
        while (true)
        {
            // `skip while` and `take while` skip or keep the elements for as long as the predicate holds. `while` is a keyword,
            // so it is the marker only directly after `skip` or `take`.
            if (IsContextualWord("skip") || IsContextualWord("take"))
            {
                var kindWord = Iterator.Current.Text;
                if (Iterator.Peek(1).Type == TokenType.While)
                {
                    Iterator.NextToken();
                    Iterator.NextToken();
                    var kindWhile = kindWord == "skip" ? PagingKind.SkipWhile : PagingKind.TakeWhile;
                    paging.Add(new PagingClause(kindWhile, Expression.Parse(this)));
                    continue;
                }
            }

            PagingKind kind;
            if (IsContextualWord("skip"))
            {
                kind = PagingKind.Skip;
            }
            else if (IsContextualWord("take"))
            {
                kind = PagingKind.Take;
            }
            else
            {
                return paging;
            }

            Iterator.NextToken();
            paging.Add(new PagingClause(kind, Expression.Parse(this)));
        }
    }

    // `reverse` turns the results around after the paging. It is contextual, so it is the clause only when a result form
    // follows it. Otherwise it stays an ordinary name.
    private bool ParseReverse()
    {
        if (!IsContextualWord("reverse") || !IsResultStart(Iterator.Peek(1)))
        {
            return false;
        }

        Iterator.NextToken();
        return true;
    }

    // Whether a token can start the result of a query: `select`, `group`, or a result word of `aggregate` or `chunk`.
    private static bool IsResultStart(Token token) =>
        token.Type == TokenType.Select
        || token.Type == TokenType.Identifier && token.Text is "group" or "aggregate" or "chunk" or "collect" or "all" or "contains" or "any";

    // `orderby key [ascending | descending], key ...`. The direction is read only right after a key, so `ascending` and
    // `descending` stay ordinary names everywhere else.
    private List<OrderingClause> ParseOrderings()
    {
        var orderings = new List<OrderingClause>();
        if (!Iterator.ConsumeIfMatch(TokenType.OrderBy))
        {
            return orderings;
        }

        do
        {
            var key = Expression.Parse(this);
            var descending = false;
            if (Iterator.IsMatch(TokenType.Identifier) && Iterator.Current.Text is ("ascending" or "descending"))
            {
                descending = Iterator.Current.Text == "descending";
                Iterator.NextToken();
            }

            orderings.Add(new OrderingClause(key, descending));
        }
        while (Iterator.ConsumeIfMatch(TokenType.Comma));

        return orderings;
    }

    private AstNode ParseDiscard()
    {
        var token = Iterator.Match(TokenType.Underscore);

        return new Identifier(token.Text) { Span = (token.Start, token.End) };
    }

    private AstNode ParseSuper()
    {
        var token = Iterator.Match(TokenType.Super);

        return new SuperExpression { Span = (token.Start, token.End) };
    }

    private AstNode ParseSelf()
    {
        var token = Iterator.Match(TokenType.Self);

        return new SelfExpression { Span = (token.Start, token.End) };
    }

    // $name: a placeholder that is replaced during macro expansion.
    private AstNode ParsePlaceholder()
    {
        Iterator.Match(TokenType.Dollar);

        var name = ParseIdentifier();

        if (name.Name is "fields" or "properties" && TryParseMemberLoop(name) is { } loop)
            return loop;

        if (name.Name == "code" && TryParseRuleCode(name) is { } code)
            return code;

        // `$fields { … }` and `$fields(", ") { … }` stand for a repetition that the mixin expander replaces. The block
        // is skipped here, because its content is not a statement of this document.
        SkipPlaceholderArguments();

        // `$elementType[n]` creates an array of the element type, as `i32[n]` does once the text path has written it.
        if (name.Name == "elementType" && Iterator.ConsumeIfMatch(TokenType.OpenSquare))
            return SyntaxTree.ArrayInstantiation(new Placeholder(name),
                Expression.ParseList(this, TokenType.CloseSquare));

        return new Placeholder(name);
    }

    // Reads `$code(side, subject)`: a side name, a comma and one expression. Anything else is left for the caller to
    // skip, with the position and the messages as they were.
    public RuleCode? TryParseRuleCode(Identifier name)
    {
        var start = Iterator.Position;
        var messages = Messages.Count;
        var iteratorMessages = Iterator.Messages.Count;

        RuleCode? code = null;

        if (Iterator.ConsumeIfMatch(TokenType.OpenParen) && Iterator.IsMatch(TokenType.Identifier)
                                                          && Iterator.Peek(1).Type == TokenType.Comma)
        {
            var side = Iterator.NextToken().Text;
            Iterator.NextToken();

            var subject = Expression.ParseOrNull(this);

            if (subject is not null && Iterator.IsMatch(TokenType.CloseParen)
                && Messages.Count == messages && Iterator.Messages.Count == iteratorMessages)
            {
                Iterator.NextToken();
                code = new RuleCode(name, side, subject);
            }
        }

        if (code is null)
        {
            Iterator.Position = start;
            Messages.RemoveRange(messages, Messages.Count - messages);
            Iterator.Messages.RemoveRange(iteratorMessages, Iterator.Messages.Count - iteratorMessages);
        }

        return code;
    }

    // Reads `$fields(' + ", " + ') { expression }` and `$properties(' + ", " + ') { expression }`: the separator is an
    // operator, a string and the same operator, and the block holds one expression. Anything else is left for the
    // caller to skip, with the position and the messages as they were.
    private AstNode? TryParseMemberLoop(Identifier name)
    {
        var start = Iterator.Position;
        var messages = Messages.Count;
        var iteratorMessages = Iterator.Messages.Count;

        AstNode? loop = null;

        if (Iterator.ConsumeIfMatch(TokenType.OpenParen))
        {
            var separator = new List<Token>();

            while (!Iterator.IsMatch(TokenType.CloseParen) && !Iterator.IsMatch(TokenType.EOF))
                separator.Add(Iterator.NextToken());

            if (Iterator.ConsumeIfMatch(TokenType.CloseParen) && Iterator.IsMatch(TokenType.OpenCurly)
                && ReadSeparator(separator) is var (@operator, text))
            {
                Iterator.NextToken();
                var body = Expression.ParseOrNull(this);

                if (body is not null && Iterator.IsMatch(TokenType.CloseCurly)
                    && Messages.Count == messages && Iterator.Messages.Count == iteratorMessages)
                {
                    Iterator.NextToken();
                    loop = new MemberLoopExpression(name,
                        name.Name == "properties" ? MixinMemberKindName.Property : MixinMemberKindName.Field, @operator,
                        text, body);
                }
            }
        }

        if (loop is null)
        {
            Iterator.Position = start;
            Messages.RemoveRange(messages, Messages.Count - messages);
            Iterator.Messages.RemoveRange(iteratorMessages, Iterator.Messages.Count - iteratorMessages);
        }

        return loop;
    }

    // `' + ", " + '` is read as the operator `+`, the text `, ` and the operator again. The lexer reads the quotes of the
    // separator as one character literal, so the tokens are looked at as the text they stand for.
    private static (string Operator, string Text)? ReadSeparator(List<Token> tokens)
    {
        var text = string.Concat(tokens.Select(token => token.Text));
        var open = text.IndexOf('"');
        var close = text.LastIndexOf('"');

        if (open < 0 || close <= open)
            return null;

        var before = text[..open].Trim(' ', '\'');
        var after = text[(close + 1)..].Trim(' ', '\'');

        return before.Length > 0 && before == after ? (before, text[(open + 1)..close]) : null;
    }

    // Consumes the optional `(", ")` separator and the `{ … }` block of a placeholder, without reading the block.
    // The mixin expander works on the source text of the mixin, so only the surrounding declaration must stay
    // parseable. A `$`-placeholder without a block is a value, and nothing is consumed for it.
    public void SkipPlaceholderArguments()
    {
        if (Iterator.IsMatch(TokenType.OpenParen))
        {
            Iterator.NextToken();

            while (!Iterator.IsMatch(TokenType.CloseParen) && !Iterator.IsMatch(TokenType.EOF))
                Iterator.NextToken();

            Iterator.Match(TokenType.CloseParen);
        }

        if (!Iterator.IsMatch(TokenType.OpenCurly))
            return;

        var depth = 0;

        do
        {
            if (Iterator.IsMatch(TokenType.OpenCurly))
                depth++;
            else if (Iterator.IsMatch(TokenType.CloseCurly))
                depth--;

            Iterator.NextToken();
        }
        while (depth > 0 && !Iterator.IsMatch(TokenType.EOF));
    }

    // True when the tokens up to the closing `]>` hold no semicolon, so the rest is one expression.
    private bool IsBareExpressionBeforeClose()
    {
        for (var offset = 0; ; offset++)
        {
            var token = Iterator.Peek(offset);
            if (token.Type is TokenType.EOF or TokenType.Semicolon)
            {
                return false;
            }

            if (token.Type == TokenType.CloseSquare && Iterator.Peek(offset + 1).Type == TokenType.GreaterThan)
            {
                return true;
            }
        }
    }

    // A missing closing token has no position, so the range of incomplete input can be empty or inverted.
    private string SourceBetween(int start, int end)
    {
        start = Math.Clamp(start, 0, Document.Length);
        return Document.Text.Substring(start, Math.Clamp(end, start, Document.Length) - start);
    }

    // <[ statements ]>: the body ends at a `]` directly followed by `>`.
    private AstNode ParseQuasiQuote()
    {
        Iterator.Match(TokenType.LessThan);
        var openToken = Iterator.Match(TokenType.OpenSquare);

        var body = new List<AstNode>();
        while (!(Iterator.IsMatch(TokenType.CloseSquare) && Iterator.Peek(1).Type == TokenType.GreaterThan)
               && !Iterator.IsMatch(TokenType.EOF))
        {
            // A bare expression right before `]>` needs no semicolon, as in `<[ $x.Length ]>`.
            if (IsBareExpressionBeforeClose())
            {
                body.Add(Expression.Parse(this));
                continue;
            }

            body.Add(InvokeStatementParsePoint());
        }

        var closeToken = Iterator.Match(TokenType.CloseSquare);
        Iterator.Match(TokenType.GreaterThan);

        // The source between the brackets is kept so macro expansion can parse a fresh copy of the template.
        var source = SourceBetween(openToken.End, closeToken.Start);

        return new QuasiQuote(body, source);
    }

    // #name(args): the name is required, the argument list may be empty.
    // Each argument's source text is kept, so macro expansion can parse a fresh copy per use of a parameter.
    private AstNode ParseMacroCall()
    {
        Iterator.Match(TokenType.Hash);

        // The name may be a keyword such as `typeof`, since `#` already marks it as a macro.
        var nameToken = Iterator.Current;
        Iterator.NextToken();
        var name = new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) };

        var arguments = new List<AstNode>();
        var sources = new List<string>();
        if (Iterator.ConsumeIfMatch(TokenType.OpenParen))
        {
            while (!Iterator.IsMatch(TokenType.CloseParen) && !Iterator.IsMatch(TokenType.EOF))
            {
                var startToken = Iterator.Current;

                // A named argument `name: value` is written as in a call of a function, so a macro can take a condition
                // such as `inNamespace: "App"`.
                // A condition name may be a keyword, such as `implements`, so any word before the colon counts.
                if (Iterator.Current.Text.Length > 0 && char.IsLetter(Iterator.Current.Text[0])
                    && Iterator.Peek(1).Type == TokenType.Colon)
                {
                    var argumentName = Iterator.NextToken().Text;
                    Iterator.NextToken();
                    arguments.Add(new NamedArgument(argumentName, Expression.Parse(this)));
                }
                else
                {
                    arguments.Add(Expression.Parse(this));
                }

                var endToken = Iterator.Prev;
                sources.Add(SourceBetween(startToken.Start, endToken.End));

                if (!Iterator.ConsumeIfMatch(TokenType.Comma))
                {
                    break;
                }
            }

            Iterator.Match(TokenType.CloseParen);
        }

        // A trailing `{ ... }` is a block argument. Its source text is kept like an expression argument's.
        string? blockSource = null;
        if (Iterator.IsMatch(TokenType.OpenCurly))
        {
            var openToken = Iterator.Current;
            Statement.ParseBlock(this);
            var closeToken = Iterator.Prev;
            blockSource = SourceBetween(openToken.Start + 1, closeToken.Start);
        }

        return new MacroCallExpression(name, arguments, sources, blockSource);
    }

    private AstNode ParseArrayLiteral()
    {
        Iterator.NextToken();

        var elements = ParseArrayElements();

        return SyntaxTree.ArrayInstantiation(elements);
    }

    // Parses the entries of a collection literal after its opening `[` and consumes the closing `]`. A leading `..`
    // starts a spread entry; anywhere else `..` stays the range operator of an expression.
    internal List<AstNode> ParseArrayElements()
    {
        var elements = new List<AstNode>();

        if (Iterator.IsMatch(TokenType.CloseSquare))
        {
            Iterator.Match(TokenType.CloseSquare);
            return elements;
        }

        do
        {
            var startToken = Iterator.Current;
            AstNode? item;

            if (Iterator.Current.Type == TokenType.RangeOperator)
            {
                var spreadToken = Iterator.NextToken();
                if (Iterator.IsMatch(TokenType.CloseSquare) || Iterator.IsMatch(TokenType.Comma) || Iterator.AtEnd)
                {
                    AddError("Expected an expression after '..'");
                    break;
                }

                var source = Expression.ParseOrNull(this);
                if (source is null)
                {
                    break;
                }

                item = new SpreadExpression(source) { Span = (spreadToken.Start, Iterator.Prev.End) };
            }
            else
            {
                item = Expression.ParseOrNull(this);
            }

            if (item is null)
            {
                break;
            }

            RecordSpan(item, startToken);
            elements.Add(item);

            if (Iterator.IsMatch(TokenType.Comma) && Iterator.Peek(1).Type == TokenType.CloseSquare)
            {
                AddError("Trailing comma is forbidden");
                Iterator.Match(TokenType.Comma);
            }

            if (Iterator.AtEnd)
            {
                break;
            }
        } while (Iterator.ConsumeIfMatch(TokenType.Comma));

        Iterator.Match(TokenType.CloseSquare);

        return elements;
    }

    private AstNode? InvokeExpressionParsePoint(ParsePointCollection parsePoints)
    {
        var token = Iterator.Current;
        var type = token.Type;

        if (parsePoints.TryGetValue(type, out var value))
        {
            Iterator.NextToken();

            return value(Iterator, this);
        }

        AddError("Unexpected Expression " + token);
        return null;
    }

    private AstNode? ParseBinNumber()
    {
        var valueToken = Iterator.NextToken().Text;

        // An integer literal without a suffix is an i32, the same as a decimal one.
        var success = NumberLiterals.TryParseInt(valueToken, 2, out int result);

        if (!success)
        {
            AddError($"'{valueToken}' is not a binary number that fits an i32");

            return null;
        }

        return new LiteralNode(result);
    }

    private AstNode ParseBooleanLiteral(bool value)
    {
        Iterator.NextToken();

        return new LiteralNode(value);
    }

    private AstNode ParseChar()
    {
        var text = Iterator.NextToken().Text;
        var unescaped = NumberLiterals.UnescapeCStyle(text);

        // A char literal holds exactly one character, such as 'a' or '\n'.
        if (unescaped.Length != 1)
        {
            AddError($"A char literal holds exactly one character: '{text}'");

            return new LiteralNode(default(char));
        }

        return new LiteralNode(unescaped[0]);
    }

    private AstNode? ParseHexNumber()
    {
        var valueToken = Iterator.NextToken();

        var parseSuccess = NumberLiterals.TryParseHex(valueToken.Text, out var result);

        if (!parseSuccess)
        {
            AddError($"'{valueToken.Text}' is not a hexadecimal number that fits");

            return null;
        }

        return new LiteralNode(result);
    }

    // The suffix names the type of the number: `1024us` is a `u16`, `1.5f` a `f32`. The literal takes that type
    // directly, so no conversion is needed later. A number that does not fit is reported, so a suffix never silently
    // changes the value.
    private AstNode? ApplySuffix(AstNode? node, PrimType type)
    {
        if (node is not LiteralNode literal)
        {
            return node;
        }

        try
        {
            var converted = literal.Value switch
            {
                int value => ToSuffixType(value, type),
                ulong value => ToSuffixType(value, type),
                double value when type == PrimType.Single => (object)(float)value,
                double value => (object)value,
                _ => throw new FormatException()
            };

            return new LiteralNode(converted);
        }
        catch (Exception e) when (e is OverflowException or FormatException or InvalidCastException)
        {
            AddError($"The number does not fit '{type.Name}'");

            return null;
        }
    }

    // The value as the suffix's own .NET type. A checked conversion throws when the number does not fit, so it is
    // reported instead of wrapping around.
    private static object ToSuffixType(int value, PrimType type)
    {
        // Each arm is boxed on its own. Without the cast, C# finds one common numeric type for the arms, which turns
        // every value into a double and loses the suffix's type.
        return type switch
        {
            _ when type == PrimType.Byte => (object)checked((byte)value),
            _ when type == PrimType.SByte => (object)checked((sbyte)value),
            _ when type == PrimType.Int16 => (object)checked((short)value),
            _ when type == PrimType.UInt16 => (object)checked((ushort)value),
            _ when type == PrimType.Int32 => (object)checked(value),
            _ when type == PrimType.UInt32 => (object)checked((uint)value),
            _ when type == PrimType.Int64 => (object)(long)value,
            _ when type == PrimType.UInt64 => (object)checked((ulong)value),
            _ when type == PrimType.Single => (object)(float)value,
            _ when type == PrimType.Double => (object)(double)value,
            _ => throw new FormatException()
        };
    }

    // The same conversion for digits that do not fit an i32. A checked conversion throws when they do not fit the type.
    private static object ToSuffixType(ulong value, PrimType type)
    {
        return type switch
        {
            _ when type == PrimType.Byte => (object)checked((byte)value),
            _ when type == PrimType.SByte => (object)checked((sbyte)value),
            _ when type == PrimType.Int16 => (object)checked((short)value),
            _ when type == PrimType.UInt16 => (object)checked((ushort)value),
            _ when type == PrimType.Int32 => (object)checked((int)value),
            _ when type == PrimType.UInt32 => (object)checked((uint)value),
            _ when type == PrimType.Int64 => (object)checked((long)value),
            _ when type == PrimType.UInt64 => (object)value,
            _ when type == PrimType.Single => (object)(float)value,
            _ when type == PrimType.Double => (object)(double)value,
            _ => throw new FormatException()
        };
    }

    // `1.5m` is read from the written digits with the invariant culture, so the value of the literal does not depend
    // on the machine that compiles it.
    private AstNode? AsDecimal(string text)
    {
        if (decimal.TryParse(text.Replace("_", string.Empty), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            return new LiteralNode(value);
        }

        AddError($"'{text}' is not a decimal number");

        return null;
    }

    // True when the current `<` is directly followed by another `<`, which makes the pair a shift operator.
    private bool IsTouchingLessThan() =>
        Iterator.Peek(1).Type == TokenType.LessThan && Iterator.Peek(1).Start == Iterator.Current.End;

    // A name written directly behind the number, as in `1024us`. A name after a space is the next token.
    private bool HasSuffixDirectlyAfter() =>
        Iterator.Current.Type == TokenType.Identifier && Iterator.Prev.End == Iterator.Current.Start;

    // The digits of a signed type's smallest value do not fit that type on their own: `128b` is too large, `-128b` is
    // not. So the digits behind a `-` are read together with the sign. In front of a member access the sign applies to
    // the result of the access, so the number stays on its own there.
    internal LiteralNode? ParseSignedMinimum()
    {
        var number = Iterator.Current;
        if (number.Type != TokenType.Number || !NumberLiterals.TryParseUInt(number.Text, 10, out var digits))
        {
            return null;
        }

        var next = Iterator.Peek(1);
        var suffix = next.Type == TokenType.Identifier && next.Start == number.End ? next.Text.ToLower() : null;

        object? minimum = (suffix, digits) switch
        {
            ("b", 128UL) => (object)sbyte.MinValue,
            ("s", 32768UL) => (object)short.MinValue,
            (null, 2147483648UL) => (object)int.MinValue,
            ("l", 9223372036854775808UL) => (object)long.MinValue,
            _ => null
        };

        var length = suffix is null ? 1 : 2;
        if (minimum is null || Iterator.Peek(length).Type is TokenType.Dot or TokenType.ColonColon)
        {
            return null;
        }

        for (var i = 0; i < length; i++)
        {
            Iterator.NextToken();
        }

        return new LiteralNode(minimum);
    }

    private AstNode ParseNumber()
    {
        var token = Iterator.NextToken();
        var text = token.Text;

        AstNode? result;
        if (text.Contains('.'))
        {
            var value = NumberLiterals.ParseDouble(text);

            result = new LiteralNode(value);
        }
        else
        {
            var success = NumberLiterals.TryParseInt(text, 10, out int value);

            if (!success && HasSuffixDirectlyAfter() && NumberLiterals.TryParseUInt(text, 10, out var wide))
            {
                // The digits are checked against the type of the suffix below, so `4000000000l` reads as an i64.
                result = new LiteralNode(wide);
            }
            else if (!success)
            {
                // A number without a suffix is an i32, so a larger one is reported instead of crashing the compile.
                AddError($"'{text}' does not fit an i32; add a suffix such as 'l' for a larger type");

                result = null;
            }
            else
            {
                result = new LiteralNode(value);
            }
        }

        // A suffix belongs to the number only when it is written directly behind it, as in `1024us`. A name after a
        // space is the next token of the surrounding expression, as in `for x in 1..3 total = total + x`.
        // The end of a token is the position behind its last character, so a suffix that follows directly starts there.
        if (Iterator.Current.Type == TokenType.Identifier && Iterator.Prev.End == Iterator.Current.Start)
        {
            var suffix = Iterator.Current.Text.ToLower();

            if (_literals.TryGetValue(suffix, out var literalType))
            {
                result = ApplySuffix(result, literalType);
            }
            else if (suffix == "m")
            {
                result = AsDecimal(token.Text);
            }
            else
            {
                AddError("Unknown Literal " + Iterator.Current.Text);

                result = null;
            }

            Iterator.NextToken();
        }

        // `5<m>` gives the number a unit. Two touching `<` are the shift `1 << 2`, which the expression parser joins.
        if (Iterator.IsMatch(TokenType.LessThan) && !IsTouchingLessThan())
        {
            Iterator.NextToken();

            var (units, operators) = UnitExpressionParser.Parse(Iterator);

            // The canonical name is what the type lookup uses; the written name keeps the case of a prefix for the
            // prefix automation (`kW` would otherwise read as `KW`, the same as `kW` and `MW`).
            result = SyntaxTree.Unit(result, ParsingUtils.CompositeUnitName(units, operators),
                ParsingUtils.WrittenUnitName(units, operators));

            Iterator.Match(TokenType.GreaterThan);
        }

        return result;
    }

    private AstNode ParseString()
    {
        var valueToken = Iterator.NextToken();

        if (!InterpolatedStringParser.HasHole(valueToken.Text))
        {
            return new LiteralNode(InterpolatedStringParser.UnescapeText(valueToken.Text));
        }

        return ParseInterpolatedString(valueToken);
    }

    // The text of the literal starts one character after the opening quote in the document. A hole's expression is
    // parsed from a copy of the document that is blank up to the hole, so its tokens keep their positions.
    private AstNode ParseInterpolatedString(Token valueToken)
    {
        var text = valueToken.Text;
        var textStart = valueToken.Start + 1;
        var parts = new List<InterpolatedStringPart>();
        var literal = new StringBuilder();

        for (var i = 0; i < text.Length;)
        {
            if (text[i] == '\\' && i + 1 < text.Length)
            {
                literal.Append(text[i]).Append(text[i + 1]);
                i += 2;
                continue;
            }

            if (text[i] == '$' && i + 1 < text.Length && text[i + 1] == '{')
            {
                var close = InterpolatedStringParser.FindClosingBrace(text, i + 1);
                if (close < 0)
                {
                    Messages.Add(Message.Error("Unterminated '${' in interpolated string",
                        Document.SafePosition(textStart + i, 2, valueToken.Line, valueToken.Column + i + 1)));
                    literal.Append(text[i]);
                    i++;
                    continue;
                }

                FlushText(parts, literal);
                var inner = text[(i + 2)..close];
                var (expression, alignment, format) = InterpolatedStringParser.SplitHole(inner);
                parts.Add(BuildHole(expression, alignment, format, textStart + i + 2, valueToken));
                i = close + 1;
                continue;
            }

            if (text[i] == '$' && i + 1 < text.Length && (char.IsLetter(text[i + 1]) || text[i + 1] == '_'))
            {
                var end = i + 1;
                while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_'))
                {
                    end++;
                }

                FlushText(parts, literal);
                var name = text[(i + 1)..end];
                parts.Add(BuildHole(name, null, null, textStart + i + 1, valueToken));
                i = end;
                continue;
            }

            literal.Append(text[i]);
            i++;
        }

        FlushText(parts, literal);

        return new InterpolatedStringExpression(parts) { Span = (valueToken.Start, valueToken.End) };
    }

    private static void FlushText(List<InterpolatedStringPart> parts, StringBuilder literal)
    {
        if (literal.Length == 0)
        {
            return;
        }

        parts.Add(new InterpolatedStringText(NumberLiterals.UnescapeCStyle(literal.ToString())));
        literal.Clear();
    }

    // Parses the expression of a hole. The expression is read from a document that is blank up to its position, so the
    // tokens of the expression keep their line and column in the file.
    private InterpolatedStringHole BuildHole(string expression, string? alignment, string? format, int documentStart,
        Token valueToken)
    {
        var value = ParseHoleExpression(expression, documentStart);
        var alignmentNode = alignment is null ? null : ParseHoleExpression(alignment, documentStart + expression.Length + 1);

        return new InterpolatedStringHole(value ?? new NoneLiteral(), alignmentNode, format);
    }

    private AstNode? ParseHoleExpression(string text, int documentStart)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            Messages.Add(Message.Error("A hole in an interpolated string needs an expression",
                Document.SafePosition(documentStart, 1, 1, 1)));
            return null;
        }

        var padded = new string(' ', documentStart) + text;
        var holeDocument = new TextFile(Document.Name, padded);
        var lexer = new Lexer();
        var tokens = lexer.Tokenize(holeDocument);
        var holeParser = new Parser(holeDocument, tokens, Messages) { Depth = Depth };
        var node = Expression.ParseOrNull(holeParser);
        Messages.AddRange(lexer.Messages);

        return node;
    }
}