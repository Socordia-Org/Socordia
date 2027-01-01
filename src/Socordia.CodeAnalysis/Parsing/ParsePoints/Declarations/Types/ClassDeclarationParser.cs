using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Expressions;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class ClassDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var keywordToken = iterator.Prev;

        var nameToken = iterator.Match(TokenType.Identifier);
        var typeParameters = ParseTypeParameters(parser, out var typeParameterDefaults,
            out var typeParameterVariances);

        // A primary constructor looks like C#'s: the parameters follow the type's name.
        var primaryParameters = new List<ParameterDeclaration>();
        if (iterator.ConsumeIfMatch(TokenType.OpenParen))
        {
            primaryParameters = ParameterDeclarationParser.ParseList(parser);
        }

        var inheritances = new List<TypeName>();
        TypeName? baseType = null;
        var baseArguments = new List<AstNode>();
        var includes = new List<MixinReference>();

        if (iterator.ConsumeIfMatch(TokenType.Colon))
        {
            inheritances = ParsingHelpers.ParseSeperated(parser, TokenType.OpenCurly, ParseInheritance(baseArguments),
                TokenType.Comma, false);
        }

        while (iterator.IsMatch(TokenType.Includes))
        {
            iterator.NextToken();
            includes.AddRange(MixinReferenceParser.ParseList(parser));
        }

        var genericConstraints = ParseGenericConstraints(parser);
        var members = ParsingHelpers.ParseDeclarationMembers<AstNode>(parser);
        return new ClassDeclaration(nameToken.Text, baseType, inheritances, members, includes, primaryParameters,
            typeParameters, genericConstraints, typeParameterDefaults, typeParameterVariances, baseArguments);
    }

    // One entry of the inheritance list. A type followed by `(` takes the arguments of the base constructor there,
    // as in `Car("Red")`; they are stored in `baseArguments` for the class.
    private static Func<Parser, TypeName> ParseInheritance(List<AstNode> baseArguments) => parser =>
    {
        var type = TypeNameParser.Parse(parser);
        if (parser.Iterator.ConsumeIfMatch(TokenType.OpenParen))
        {
            baseArguments.AddRange(IdentifierParser.ParseCallArguments(parser));
        }

        return type;
    };

    // `<T, U>` between the name of a class or struct and its primary constructor or body.
    internal static List<string> ParseTypeParameters(Parser parser) =>
        ParseTypeParameters(parser, out _, out _);

    internal static List<string> ParseTypeParameters(Parser parser, out List<TypeName?> defaults) =>
        ParseTypeParameters(parser, out defaults, out _);

    // `<out T, in U = string>`: a parameter may be marked `in` or `out`, and may name a default type after `=`.
    // The defaults and variances line up with the names; a parameter without a default has null there.
    internal static List<string> ParseTypeParameters(Parser parser, out List<TypeName?> defaults,
        out List<TypeParameterVariance> variances)
    {
        var iterator = parser.Iterator;
        var result = new List<string>();
        defaults = [];
        variances = [];

        if (!iterator.ConsumeIfMatch(TokenType.LessThan))
            return result;

        while (!iterator.IsMatch(TokenType.GreaterThan) && !iterator.AtEnd)
        {
            var variance = TypeParameterVariance.None;
            if (iterator.ConsumeIfMatch(TokenType.In))
                variance = TypeParameterVariance.Contravariant;
            else if (iterator.ConsumeIfMatch(TokenType.Out))
                variance = TypeParameterVariance.Covariant;

            var parameter = iterator.Match(TokenType.Identifier);
            TypeName? defaultType = null;
            if (iterator.ConsumeIfMatch(TokenType.EqualsToken))
            {
                defaultType = TypeNameParser.Parse(parser);
            }

            // A failed match has no name, and the three lists stay aligned.
            if (parameter.Text.Length > 0)
            {
                result.Add(parameter.Text);
                variances.Add(variance);
                defaults.Add(defaultType);
            }

            if (!iterator.ConsumeIfMatch(TokenType.Comma))
                break;
        }

        iterator.Match(TokenType.GreaterThan);
        return result;
    }

    // `where T : class, IDisposable, new() where U : struct` after the type header and before the body.
    internal static List<GenericConstraintClause> ParseGenericConstraints(Parser parser)
    {
        var iterator = parser.Iterator;
        var clauses = new List<GenericConstraintClause>();

        while (iterator.ConsumeIfMatch(TokenType.Where))
        {
            var parameter = iterator.Match(TokenType.Identifier);
            var clause = new GenericConstraintClause(parameter.Text);
            iterator.Match(TokenType.Colon);

            do
            {
                if (iterator.ConsumeIfMatch(TokenType.Class))
                {
                    clause.Constraints.Add(new GenericConstraint(GenericConstraintKind.Class));
                }
                else if (iterator.ConsumeIfMatch(TokenType.Struct))
                {
                    clause.Constraints.Add(new GenericConstraint(GenericConstraintKind.Struct));
                }
                else if (iterator.IsMatch(TokenType.Identifier)
                         && iterator.Current.Text is "unmanaged" or "notnull")
                {
                    var keyword = iterator.NextToken().Text;
                    clause.Constraints.Add(new GenericConstraint(keyword == "unmanaged"
                        ? GenericConstraintKind.Unmanaged
                        : GenericConstraintKind.NotNull));
                }
                else if (iterator.IsMatch(TokenType.Identifier) && iterator.Current.Text == "new"
                         && iterator.Peek(1).Type == TokenType.OpenParen)
                {
                    iterator.NextToken();
                    iterator.Match(TokenType.OpenParen);
                    iterator.Match(TokenType.CloseParen);
                    clause.Constraints.Add(new GenericConstraint(GenericConstraintKind.New));
                }
                else if (iterator.ConsumeIfMatch(TokenType.Default))
                {
                    clause.Constraints.Add(new GenericConstraint(GenericConstraintKind.Default));
                }
                else
                {
                    clause.Constraints.Add(new GenericConstraint(TypeNameParser.Parse(parser)));
                }
            }
            while (iterator.ConsumeIfMatch(TokenType.Comma));

            clauses.Add(clause);
        }

        return clauses;
    }
}