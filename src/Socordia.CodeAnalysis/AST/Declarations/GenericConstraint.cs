using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public enum GenericConstraintKind
{
    Class,
    Struct,
    New,
    Unmanaged,
    NotNull,
    Default,
    Type
}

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

public sealed class GenericConstraintClause
{
    public GenericConstraintClause(string parameter)
    {
        Parameter = parameter;
    }

    public string Parameter { get; }

    public List<GenericConstraint> Constraints { get; } = [];
}
