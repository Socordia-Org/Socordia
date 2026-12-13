using System.Text;

namespace Socordia.CodeAnalysis.AST.TypeNames;

// The type `T[]` or `T[,]`. The dimension count is 1 for `[]`, 2 for `[,]` and so on.
public class ArrayTypeName : TypeName
{
    public ArrayTypeName(TypeName elementType, int dimensions)
    {
        Children.Add(elementType);
        Properties.Set(nameof(Dimensions), dimensions);
    }

    public TypeName ElementType => (TypeName)Children[0];
    public int Dimensions => Properties.GetOrThrow<int>(nameof(Dimensions));

    public override string ToString()
    {
        var builder = new StringBuilder();
        builder.Append(ElementType);
        builder.Append('[');
        builder.Append(',', Dimensions - 1);
        builder.Append(']');
        return builder.ToString();
    }
}
