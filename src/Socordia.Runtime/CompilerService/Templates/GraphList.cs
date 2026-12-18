namespace Socordia.Core.CompilerService.Templates;

// A list. The type of its elements is kept, because a property is read back with the exact type of the list.
public sealed class GraphList(string elementType, GraphValue[] items) : GraphValue
{
    public string ElementType { get; } = elementType;

    public GraphValue[] Items { get; } = items;
}
