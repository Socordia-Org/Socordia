namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// A node of the code a mixin generates, as the graph holds it: the kind of the node, its properties and its children.
// The kind is the full name of the node class, not source text.
public sealed record TemplateSyntax(
    string Kind,
    IReadOnlyList<KeyValuePair<string, SyntaxValue>> Properties,
    IReadOnlyList<TemplateSyntax> Children);
