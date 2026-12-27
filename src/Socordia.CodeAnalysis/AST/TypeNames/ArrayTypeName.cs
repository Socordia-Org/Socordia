using System.Text;

namespace Socordia.CodeAnalysis.AST.TypeNames;

// The type `T[]` or `T[,]`. The dimension count is 1 for `[]`, 2 for `[,]` and so on. A single-dimensional array is
// immutable by default; `mut T[]` marks it as a mutable CLR array.
public class ArrayTypeName : TypeName
{
    public ArrayTypeName(TypeName elementType, int dimensions, bool isMutable = false)
    {
        Children.Add(elementType);
        Properties.Set(nameof(Dimensions), dimensions);
        Properties.Set(nameof(IsMutable), isMutable);
    }

    public TypeName ElementType => (TypeName)Children[0];
    public int Dimensions => Properties.GetOrThrow<int>(nameof(Dimensions));
    public bool IsMutable
    {
        get => Properties.GetOrDefault<bool>(nameof(IsMutable));
        set => Properties.Set(nameof(IsMutable), value);
    }

    public override string ToString()
    {
        var builder = new StringBuilder();

        if (IsMutable)
            builder.Append("mut ");

        builder.Append(ElementType);
        builder.Append('[');
        builder.Append(',', Dimensions - 1);
        builder.Append(']');
        return builder.ToString();
    }
}
