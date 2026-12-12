using MrKWatkins.Ast;

namespace Socordia.CodeAnalysis.AST;

public class AstNode : PropertyNode<AstNode>
{
    public object? Tag { get; set; }

    // Character offsets of the node's first and last token in its document, or null for synthesized nodes.
    public (int Start, int End)? Span { get; set; }
}