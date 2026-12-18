namespace Socordia.Core.CompilerService.Templates;

// A node of the code a mixin generates: the full name of its kind, its properties and its children. A node as the value
// of a property is a `GraphValue` as well, so a type name or a default value can be one.
public sealed class GraphNode(string kind, GraphProperty[] properties, GraphNode[] children) : GraphValue
{
    public string Kind { get; } = kind;

    public GraphProperty[] Properties { get; } = properties;

    public GraphNode[] Children { get; } = children;
}
