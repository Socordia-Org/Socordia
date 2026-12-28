using System.Text;

namespace Socordia.CodeAnalysis.AST.TypeNames;

// The type `(T1, T2, ...)` of a tuple. The element types are the children, in order, so each one keeps its own parent.
public class TupleTypeName : TypeName
{
    public TupleTypeName(List<TypeName> elements)
    {
        foreach (var element in elements)
        {
            Children.Add(element);
        }
    }

    public IEnumerable<TypeName> Elements => Children.OfType<TypeName>();

    // The name of each element in order, or null for an element written without one: `(x: i32, i32)`.
    public List<string?> ElementNames { get; } = [];

    public override string ToString()
    {
        var builder = new StringBuilder("(");
        builder.Append(string.Join(", ", Elements.Select((element, index) =>
            ElementNames.Count > index && ElementNames[index] is { } name ? $"{name}: {element}" : element.ToString())));
        builder.Append(')');
        return builder.ToString();
    }
}
