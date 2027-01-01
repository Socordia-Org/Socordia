using Attribute = Socordia.CodeAnalysis.AST.Attribute;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// `mixin Name(parameters) for class, struct requires IComparable { attributes, implements, implement SELF, members }`.
public sealed class MixinDeclarationParser : IParsePoint
{
    // `<T, ...TNode>`: the type parameters of a mixin, where the last one may be variadic. A variadic parameter must be
    // last, must be the only one, and cannot have a default. Each violation is reported where it is written.
    private static List<string> ParseMixinTypeParameters(Parser parser, out List<TypeName?> defaults,
        out List<TypeParameterVariance> variances, out bool variadic)
    {
        variadic = false;
        var iterator = parser.Iterator;
        var result = new List<string>();
        defaults = [];
        variances = [];

        if (!iterator.ConsumeIfMatch(TokenType.LessThan))
            return result;

        while (!iterator.IsMatch(TokenType.GreaterThan) && !iterator.AtEnd)
        {
            var isVariadic = iterator.ConsumeIfMatch(TokenType.Ellipsis);
            var variance = TypeParameterVariance.None;
            if (iterator.ConsumeIfMatch(TokenType.In))
                variance = TypeParameterVariance.Contravariant;
            else if (iterator.ConsumeIfMatch(TokenType.Out))
                variance = TypeParameterVariance.Covariant;

            // One diagnostic for a list that can not be read; the rest of the header is parsed as usual.
            if (!iterator.IsMatch(TokenType.Identifier))
            {
                parser.AddError($"Expected a type parameter name, but got '{iterator.Current.Text}'");

                while (iterator.Current.Type is not (TokenType.GreaterThan or TokenType.For or TokenType.Requires
                           or TokenType.Includes or TokenType.OpenCurly or TokenType.EOF))
                    iterator.NextToken();

                iterator.ConsumeIfMatch(TokenType.GreaterThan);
                return result;
            }

            var parameter = iterator.NextToken();
            result.Add(parameter.Text);
            variances.Add(variance);

            TypeName? defaultType = null;
            if (iterator.ConsumeIfMatch(TokenType.EqualsToken))
                defaultType = TypeNameParser.Parse(parser);
            defaults.Add(defaultType);

            if (isVariadic)
            {
                if (variadic)
                    parser.AddError("A mixin can have only one variadic type parameter");
                else if (defaultType is not null)
                    parser.AddError($"A variadic type parameter '{parameter.Text}' cannot have a default");

                variadic = true;
            }
            else if (variadic)
            {
                parser.AddError("A variadic type parameter must be the last type parameter of a mixin");
            }

            if (!iterator.ConsumeIfMatch(TokenType.Comma))
                break;
        }

        iterator.Match(TokenType.GreaterThan);
        return result;
    }

    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var nameToken = iterator.Match(TokenType.Identifier);
        var typeParameters = ParseMixinTypeParameters(parser, out var typeParameterDefaults,
            out var typeParameterVariances, out var variadic);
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
        var memberRequirements = new List<MixinRequirement>();

        while (iterator.ConsumeIfMatch(TokenType.Requires))
            ParseRequirements(parser, requirements, memberRequirements);

        // `mixin Record includes Equality, Hashing { ... }`: the mixins whose members this one brings along.
        var includes = new List<MixinReference>();

        while (iterator.ConsumeIfMatch(TokenType.Includes))
            includes.AddRange(MixinReferenceParser.ParseList(parser));

        var genericConstraints = ClassDeclarationParser.ParseGenericConstraints(parser);

        var implementations = new List<TypeName>();
        var members = new List<AstNode>();

        // `requires` is written in the header or as the first line of the body; both end up in the same list.
        var attributes = ParseBody(parser, requirements, memberRequirements, implementations, members);

        var signature = new Signature(new Identifier(nameToken.Text) { Span = (nameToken.Start, nameToken.End) },
            new SimpleTypeName("none"), parameters, []);

        var mixin = new MixinDeclaration(signature, targetKinds, requirements, implementations, members,
            typeParameters, typeParameterDefaults, includes, genericConstraints, typeParameterVariances,
            memberRequirements, variadic);
        mixin.Attributes.AddRange(attributes);

        return mixin;
    }

    // The body holds the attributes for the target, the interfaces the target gains, and the declarations to
    // generate. An attribute that starts the body belongs to the target; later ones belong to the member below it.
    private static List<Attribute> ParseBody(Parser parser, List<TypeName> requirements,
        List<MixinRequirement> memberRequirements, List<TypeName> implementations, List<AstNode> members)
    {
        parser.Iterator.Match(TokenType.OpenCurly);

        var attributes = new List<Attribute>();
        _ = AttributeParser.TryParse(parser, out attributes);

        while (!parser.Iterator.IsMatch(TokenType.CloseCurly) && !parser.Iterator.IsMatch(TokenType.EOF))
        {
            // A doc comment before a member belongs to that member and is read by the member parser. Before anything
            // else, such as the `///` a `$doc` puts in front of `implement`, it is read here.
            if (parser.Iterator.IsMatch(TokenType.DocComment)
                && parser.Iterator.Peek(1).Type is TokenType.Implement or TokenType.Implements or TokenType.Requires
                    or TokenType.CloseCurly or TokenType.EOF)
            {
                parser.Iterator.NextToken();
                continue;
            }

            if (parser.Iterator.IsMatch(TokenType.Requires))
            {
                parser.Iterator.NextToken();
                ParseRequirements(parser, requirements, memberRequirements);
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

        return attributes;
    }

    // `requires IComparable, IDisposable;` names interfaces; `requires func Clone() -> Self;` and
    // `requires prop Count: i32;` name members with a signature. The items of one clause are separated by commas.
    private static void ParseRequirements(Parser parser, List<TypeName> requirements,
        List<MixinRequirement> memberRequirements)
    {
        var endsWithBlock = false;

        do
        {
            endsWithBlock = false;

            if (parser.Iterator.IsMatch(TokenType.Function))
            {
                parser.Iterator.NextToken();
                var signature = SignatureParser.Parse(parser);
                var parameters = signature.Parameters.ToList();

                memberRequirements.Add(MixinRequirement.Function(signature.Name.Name,
                    parameters.Select(parameter => parameter.Name).ToList(),
                    parameters.Select(parameter => parameter.Type.ToString()).ToList(),
                    (signature.ReturnType ?? new SimpleTypeName("none")).ToString()));
            }
            else if (parser.Iterator.IsMatch(TokenType.Property))
            {
                parser.Iterator.NextToken();
                var name = ParsingHelpers.Name(parser.Iterator).Text;
                parser.Iterator.Match(TokenType.Colon);
                var type = TypeNameParser.Parse(parser);

                if (parser.Iterator.IsMatch(TokenType.OpenCurly))
                {
                    parser.Iterator.NextToken();

                    while (!parser.Iterator.IsMatch(TokenType.CloseCurly) && !parser.Iterator.IsMatch(TokenType.EOF))
                        parser.Iterator.NextToken();

                    parser.Iterator.Match(TokenType.CloseCurly);
                    endsWithBlock = true;
                }

                memberRequirements.Add(MixinRequirement.Property(name, type.ToString()));
            }
            else if (parser.Iterator.IsMatch(TokenType.Let))
            {
                parser.Iterator.NextToken();
                var name = ParsingHelpers.Name(parser.Iterator).Text;
                parser.Iterator.Match(TokenType.Colon);
                var type = TypeNameParser.Parse(parser);

                memberRequirements.Add(MixinRequirement.Field(name, type.ToString()));
            }
            else if (parser.Iterator.IsMatch(TokenType.Event))
            {
                parser.Iterator.NextToken();
                var name = ParsingHelpers.Name(parser.Iterator).Text;
                parser.Iterator.Match(TokenType.Colon);
                var handlerType = TypeNameParser.Parse(parser);

                memberRequirements.Add(MixinRequirement.Event(name, handlerType.ToString()));
            }
            else
            {
                requirements.Add(TypeNameParser.Parse(parser));
            }
        } while (parser.Iterator.ConsumeIfMatch(TokenType.Comma));

        if (endsWithBlock)
            parser.Iterator.ConsumeIfMatch(TokenType.Semicolon);
        else
            parser.Iterator.Match(TokenType.Semicolon);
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