using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// `mixin Name(parameters) for class, struct requires IComparable { annotations, implements, implement SELF, members }`.
public sealed class MixinDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var nameToken = iterator.Match(TokenType.Identifier);
        var typeParameters = ClassDeclarationParser.ParseTypeParameters(parser, out var typeParameterDefaults,
            out var typeParameterVariances);
        var parameters = new List<ParameterDeclaration>();

        if (iterator.ConsumeIfMatch(TokenType.OpenParen))
            parameters = ParameterDeclarationParser.ParseList(parser);

        var targetKinds = new List<string>();

        if (iterator.ConsumeIfMatch(TokenType.For))
        {
            do
            {
                targetKinds.Add(ParseTargetKind(parser));
            } while (iterator.ConsumeIfMatch(TokenType.Comma));
        }

        var requirements = new List<TypeName>();

        while (iterator.ConsumeIfMatch(TokenType.Requires))
            requirements.AddRange(ParsingHelpers.ParseSeperated(parser, TokenType.Semicolon, TypeNameParser.Parse));

        // `mixin Record includes Equality, Hashing { ... }`: the mixins whose members this one brings along.
        var includes = new List<MixinReference>();

        while (iterator.ConsumeIfMatch(TokenType.Includes))
            includes.AddRange(MixinReferenceParser.ParseList(parser));

        var genericConstraints = ClassDeclarationParser.ParseGenericConstraints(parser);

        var implementations = new List<TypeName>();
        var members = new List<AstNode>();

        // `requires` is written in the header or as the first line of the body; both end up in the same list.
        var annotations = ParseBody(parser, requirements, implementations, members);

        var signature = new Signature(new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) },
            new SimpleTypeName("none"), parameters, []);

        var mixin = new MixinDeclaration(signature, targetKinds, requirements, implementations, members,
            typeParameters, typeParameterDefaults, includes, genericConstraints, typeParameterVariances);
        mixin.Annotations.AddRange(annotations);

        return mixin;
    }

    // The body holds the annotations for the target, the interfaces the target gains, and the declarations to
    // generate. An annotation that starts the body belongs to the target; later ones belong to the member below it.
    private static List<Annotation> ParseBody(Parser parser, List<TypeName> requirements,
        List<TypeName> implementations, List<AstNode> members)
    {
        parser.Iterator.Match(TokenType.OpenCurly);

        var annotations = new List<Annotation>();
        _ = AnnotationParser.TryParse(parser, out annotations);

        while (!parser.Iterator.IsMatch(TokenType.CloseCurly) && !parser.Iterator.IsMatch(TokenType.EOF))
        {
            if (parser.Iterator.IsMatch(TokenType.Requires))
            {
                parser.Iterator.NextToken();
                requirements.AddRange(ParsingHelpers.ParseSeperated(parser, TokenType.Semicolon,
                    TypeNameParser.Parse));
            }
            else if (parser.Iterator.IsMatch(TokenType.Implements))
            {
                parser.Iterator.NextToken();
                implementations.AddRange(ParsingHelpers.ParseSeperated(parser, TokenType.Semicolon,
                    TypeNameParser.Parse));
            }
            else if (parser.Iterator.IsMatch(TokenType.Implement))
            {
                // `implement SELF { ... }`: the members are generated for the type that includes the mixin. The block
                // is recorded with its own position, because a stage reads it back as source text.
                var start = parser.Iterator.Current;
                parser.Iterator.NextToken();

                var implementation = ImplementationDeclarationParser.Parse(parser.Iterator, parser);
                parser.RecordSpan(implementation, start);

                members.Add(implementation);
            }
            else
            {
                members.Add(TypeMemberParser.Parse(parser.Iterator, parser));
            }
        }

        parser.Iterator.Match(TokenType.CloseCurly);

        return annotations;
    }

    // `class`, `struct`, `union`, `enum` or `interface` in the `for` clause.
    private static string ParseTargetKind(Parser parser)
    {
        var token = parser.Iterator.Current;

        var kind = token.Type switch
        {
            TokenType.Class => "class",
            TokenType.Struct => "struct",
            TokenType.Union => "union",
            TokenType.Enum => "enum",
            TokenType.Interface => "interface",
            _ => null
        };

        if (kind is null)
        {
            parser.AddError($"Expected a kind of type such as 'class', but got '{token.Text}'");

            if (!parser.Iterator.IsMatch(TokenType.EOF))
                parser.Iterator.NextToken();

            return "class";
        }

        parser.Iterator.NextToken();

        return kind;
    }
}