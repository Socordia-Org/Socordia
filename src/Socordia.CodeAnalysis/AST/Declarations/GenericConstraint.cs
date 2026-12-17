using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

// One item in a `where T : ...` clause: `class`, `struct`, `new()` or a type constraint (base class, interface or
// another type parameter).
public sealed class GenericConstraint
{
    public GenericConstraint(GenericConstraintKind kind)
    {
        Kind = kind;
    }

    public GenericConstraint(TypeName type)
    {
        Kind = GenericConstraintKind.Type;
        Type = type;
    }

    public GenericConstraintKind Kind { get; }

    public TypeName? Type { get; }

    public override string ToString() => Kind switch
    {
        GenericConstraintKind.Class => "class",
        GenericConstraintKind.Struct => "struct",
        GenericConstraintKind.New => "new()",
        GenericConstraintKind.Unmanaged => "unmanaged",
        GenericConstraintKind.NotNull => "notnull",
        GenericConstraintKind.Default => "default",
        _ => Type?.ToString() ?? string.Empty
    };
}
