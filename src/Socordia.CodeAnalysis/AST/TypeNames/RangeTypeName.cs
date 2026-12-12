namespace Socordia.CodeAnalysis.AST.TypeNames;

// A range of types as an implement target, e.g. u8..u32.
public class RangeTypeName : TypeName
{
    public RangeTypeName(TypeName start, TypeName end)
    {
        Children.Add(start);
        Children.Add(end);
    }

    public TypeName Start => (TypeName)Children[0];
    public TypeName End => (TypeName)Children[1];
}
