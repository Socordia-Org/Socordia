using MrKWatkins.Ast;

namespace Socordia.CodeAnalysis.AST;

public class AstNode : PropertyNode<AstNode>
{
    public object? Tag { get; set; }

    // Character offsets of the node's first and last token in its document, or null for synthesized nodes.
    public (int Start, int End)? Span { get; set; }

    // The text the node was written as, set for the arguments of a call so a caller-info annotation can read it.
    public string? SourceText { get; set; }
}