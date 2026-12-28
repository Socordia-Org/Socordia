using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Core;
using Socordia.CodeAnalysis.Parsing;
using Socordia.CodeAnalysis.Parsing.ParsePoints;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

public sealed class ImplementationDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        TypeName target = TypeNameParser.Parse(parser);

        if (iterator.ConsumeIfMatch(TokenType.RangeOperator))
        {
            if (iterator.IsMatch(TokenType.OpenCurly))
            {
                // Open range such as `u8..`: report once and leave the brace for the member block.
                parser.AddError("Range target is missing its end type");
                target = new RangeTypeName(target, new SimpleTypeName(string.Empty));
            }
            else
            {
                target = new RangeTypeName(target, TypeNameParser.Parse(parser));
            }
        }

        // `implement BigInteger with i8..i64, string { ... }`: the block is applied once for each type of the list. An
        // item is a type name or a range of types, and the items are separated by commas.
        var withTypes = new List<TypeName>();
        if (iterator.ConsumeIfMatch(TokenType.With))
        {
            do
            {
                var start = TypeNameParser.Parse(parser);

                withTypes.Add(iterator.ConsumeIfMatch(TokenType.RangeOperator)
                    ? new RangeTypeName(start, TypeNameParser.Parse(parser))
                    : start);
            }
            while (iterator.ConsumeIfMatch(TokenType.Comma));
        }

        var includes = new List<MixinReference>();

        while (iterator.ConsumeIfMatch(TokenType.Includes))
            includes.AddRange(MixinReferenceParser.ParseList(parser));

        // `implement Point includes Equality;` names mixins and adds no members of its own.
        if (iterator.ConsumeIfMatch(TokenType.Semicolon))
            return new ImplementationDeclaration(target, [], includes, withTypes);

        var members = ParsingHelpers.ParseDeclarationMembers<AstNode>(parser);

        return new ImplementationDeclaration(target, members, includes, withTypes);
    }
}