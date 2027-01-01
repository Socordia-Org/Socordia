using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class ClassDeclaration : Declaration
{
    public ClassDeclaration(string name, TypeName? baseType, List<TypeName> inheritances,
        List<AstNode> members, List<MixinReference>? includes = null,
        List<ParameterDeclaration>? primaryParameters = null, List<string>? typeParameters = null,
        List<GenericConstraintClause>? genericConstraints = null, List<TypeName?>? typeParameterDefaults = null,
        List<TypeParameterVariance>? typeParameterVariances = null, List<AstNode>? baseArguments = null)
    {
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(Implementations), inheritances);
        Properties.Set(nameof(BaseType), baseType);
        Properties.Set(nameof(Includes), includes);
        Properties.Set(nameof(PrimaryParameters), primaryParameters ?? []);
        Properties.Set(nameof(TypeParameters), typeParameters ?? []);
        Properties.Set(nameof(GenericConstraints), genericConstraints ?? []);
        Properties.Set(nameof(TypeParameterDefaults), typeParameterDefaults ?? []);
        Properties.Set(nameof(TypeParameterVariances), typeParameterVariances ?? []);
        Properties.Set(nameof(BaseArguments), baseArguments ?? []);
        Children.Add(members);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));

    // The type parameters of `class Box<T>` / `struct Pair<T, U>`, in declaration order.
    public List<string> TypeParameters => Properties.GetOrThrow<List<string>>(nameof(TypeParameters));

    // The default type of each type parameter, aligned with TypeParameters; null where none is written.
    public List<TypeName?> TypeParameterDefaults =>
        Properties.GetOrDefault<List<TypeName?>>(nameof(TypeParameterDefaults)) ?? [];

    // The variance of each type parameter, aligned with TypeParameters; None where neither `in` nor `out` is written.
    public List<TypeParameterVariance> TypeParameterVariances =>
        Properties.GetOrDefault<List<TypeParameterVariance>>(nameof(TypeParameterVariances)) ?? [];

    // The `where` clauses of a generic class or struct, one per written clause.
    public List<GenericConstraintClause> GenericConstraints =>
        Properties.GetOrThrow<List<GenericConstraintClause>>(nameof(GenericConstraints));

    public TypeName? BaseType => Properties.GetOrThrow<TypeName>(nameof(BaseType))!;

    public List<TypeName> Implementations => Properties.GetOrThrow<List<TypeName>>(nameof(Implementations));

    // The arguments written after the base class, as in `class Audi : Car("Red")`. They are passed to the constructor
    // of the base class, so they are empty when no base class is given that way.
    public List<AstNode> BaseArguments => Properties.GetOrDefault<List<AstNode>>(nameof(BaseArguments)) ?? [];

    // The parameters of a primary constructor, written between the type's name and its body:
    // `class Point(x: i32)`. They become fields behind read-only properties, unless the parameter is `mut`.
    public List<ParameterDeclaration> PrimaryParameters =>
        Properties.GetOrDefault<List<ParameterDeclaration>>(nameof(PrimaryParameters)) ?? [];

    // The mixins the type includes, in the order they are written.
    public List<MixinReference> Includes =>
        Properties.GetOrDefault<List<MixinReference>>(nameof(Includes)) ?? [];

    // True for a class the compiler generated from an enum with `string` as its base type.
    public bool IsStringEnum { get; set; }

    // True for a type of a referenced assembly described from its metadata, rather than declared in the compilation.
    public bool FromReference { get; init; }

    // Metadata facts of a referenced type, used when a mixin asks about the target at compile time.
    public bool FromReferenceValueType { get; init; }
    public bool FromReferenceInterface { get; init; }

    public string? FromReferenceFullName { get; init; }
}