using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;
using System.Collections.Immutable;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints;

public sealed class ModifierParser
{
    private static readonly ImmutableDictionary<TokenType, Modifier> PossibleModifiers =
        new Dictionary<TokenType, Modifier>
        {
            { TokenType.Static, Modifier.Static },
            { TokenType.Async, Modifier.Async },
            { TokenType.Public, Modifier.Public },
            { TokenType.Protected, Modifier.Protected },
            { TokenType.Private, Modifier.Private },
            { TokenType.Internal, Modifier.Internal },
            { TokenType.Operator, Modifier.Operator },
            { TokenType.Abstract, Modifier.Abstract },
            { TokenType.Sealed, Modifier.Sealed },
            { TokenType.Virtual, Modifier.Virtual },
            { TokenType.Override, Modifier.Override },
            { TokenType.Extern, Modifier.Extern },
            { TokenType.Mutable, Modifier.Mutable }
        }.ToImmutableDictionary();

    // A modifier keyword standing alone as a value, as in `includes Constructor(access: internal)`. It is read as a
    // name, the way `all` is; anything else is an ordinary expression.
    public static AstNode ParseValue(Parser parser)
    {
        var iterator = parser.Iterator;

        if (!PossibleModifiers.ContainsKey(iterator.Current.Type)
            || iterator.Peek(1).Type is not (TokenType.Comma or TokenType.CloseParen))
            return Expression.Parse(parser);

        var token = iterator.NextToken();
        var name = new Identifier(token.Text);
        parser.RecordSpan(name, token);

        return name;
    }

    public static bool IsModifier(string word) =>
        PossibleModifiers.Values.Any(modifier => string.Equals(word, KeywordOf(modifier), StringComparison.Ordinal));

    private static string KeywordOf(Modifier modifier) =>
        modifier == Modifier.Mutable ? "mut" : modifier.ToString().ToLowerInvariant();

    public static bool TryParse(Parser parser, out List<Modifier> node)
    {
        var modifiers = new List<Modifier>();

        while (PossibleModifiers.ContainsKey(parser.Iterator.Current.Type))
        {
            var modifier = ParseSingle(parser.Iterator);
            if (modifiers.Contains(modifier))
            {
                continue;
            }

            modifiers.Add(modifier);
        }

        node = modifiers;

        return modifiers.Count > 0;
    }

    private static Modifier ParseSingle(TokenIterator iterator)
    {
        var currentToken = iterator.Current;
        var mod = PossibleModifiers[currentToken.Type];
        iterator.NextToken();

        return mod;
    }
}