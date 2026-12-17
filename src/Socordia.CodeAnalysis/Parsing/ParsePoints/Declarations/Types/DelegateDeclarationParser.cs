using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

namespace Socordia.CodeAnalysis.Parsing.ParsePoints.Declarations;

// `delegate Name(parameters) -> type;` declares a delegate type. The declaration has no body: its signature is the
// signature of the Invoke method of the type.
public class DelegateDeclarationParser : IParsePoint
{
    public static AstNode Parse(TokenIterator iterator, Parser parser)
    {
        // The keyword was consumed before the parse point was called, as for the other declarations.
        var signature = SignatureParser.Parse(parser);
        iterator.Match(TokenType.Semicolon);

        return new DelegateDeclaration(signature);
    }
}
