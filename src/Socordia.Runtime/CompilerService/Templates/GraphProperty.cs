namespace Socordia.Core.CompilerService.Templates;

// A property of a node of the graph.
public sealed class GraphProperty(string key, GraphValue value)
{
    public string Key { get; } = key;

    public GraphValue Value { get; } = value;
}
