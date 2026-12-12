using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing.ParsePoints.Statements;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// macro name(params) { body }
public sealed class MacroDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        var signature = SignatureParser.Parse(parser);

        var body = Statement.ParseBlock(parser);

        return new MacroDeclaration(signature, body);
    }
}