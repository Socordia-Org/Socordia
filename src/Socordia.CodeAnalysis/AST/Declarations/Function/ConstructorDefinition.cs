using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class ConstructorDefinition(Signature signature, bool isExpressionBody, Block? body)
    : FunctionDefinition(signature, isExpressionBody, body)
{
    // The arguments of the base constructor, written after the base class in the class header. They are passed to the
    // base constructor before the body runs.
    public List<AstNode> BaseArguments { get; set; } = [];
}
