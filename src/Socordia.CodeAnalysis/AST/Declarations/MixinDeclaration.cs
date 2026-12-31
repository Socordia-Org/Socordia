using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

// `mixin Equality for class, struct requires IComparable { ... }`. The body holds the declarations a type gains by
// including the mixin: members in an `implement SELF` block, interfaces, and attributes for the target.
public class MixinDeclaration : Declaration
{
    public MixinDeclaration(Signature signature, List<string> targetKinds, List<TypeName> requirements,
        List<TypeName> implementations, List<AstNode> members, List<string>? typeParameters = null,
        List<TypeName?>? typeParameterDefaults = null, List<MixinReference>? includes = null,
        List<GenericConstraintClause>? genericConstraints = null,
        List<TypeParameterVariance>? typeParameterVariances = null,
        List<MixinRequirement>? memberRequirements = null, bool variadicTypeParameter = false)
    {
        Children.Add(signature);
        Children.Add(members);
        Properties.Set(nameof(TargetKinds), targetKinds);
        Properties.Set(nameof(Requirements), requirements);
        Properties.Set(nameof(Implementations), implementations);
        Properties.Set(nameof(TypeParameters), typeParameters ?? []);
        Properties.Set(nameof(TypeParameterDefaults), typeParameterDefaults ?? []);
        Properties.Set(nameof(TypeParameterVariances), typeParameterVariances ?? []);
        Properties.Set(nameof(Includes), includes ?? []);
        Properties.Set(nameof(GenericConstraints), genericConstraints ?? []);
        Properties.Set(nameof(MemberRequirements), memberRequirements ?? []);
        Properties.Set(nameof(VariadicTypeParameter), variadicTypeParameter);
    }

    // The `where` clauses of a generic mixin, one per written clause.
    public List<GenericConstraintClause> GenericConstraints =>
        Properties.GetOrThrow<List<GenericConstraintClause>>(nameof(GenericConstraints));

    // The mixins this mixin brings along when a type includes it, such as `Equality` and `Hashing` for a record.
    public List<MixinReference> Includes =>
        Properties.GetOrDefault<List<MixinReference>>(nameof(Includes)) ?? [];

    public Signature Signature => (Signature)Children[0];
    public string Name => Signature.Name.Name;
    public IEnumerable<ParameterDeclaration> Parameters => Signature.Parameters;

    // The type parameters of `mixin Foo<T>`, in declaration order.
    public List<string> TypeParameters => Properties.GetOrThrow<List<string>>(nameof(TypeParameters));

    // The default type of each type parameter, aligned with TypeParameters; null where none is written.
    public List<TypeName?> TypeParameterDefaults =>
        Properties.GetOrDefault<List<TypeName?>>(nameof(TypeParameterDefaults)) ?? [];

    // Whether the last type parameter is variadic, written `...T`, and takes any number of type arguments.
    public bool VariadicTypeParameter => Properties.GetOrThrow<bool>(nameof(VariadicTypeParameter));

    public List<TypeParameterVariance> TypeParameterVariances =>
        Properties.GetOrDefault<List<TypeParameterVariance>>(nameof(TypeParameterVariances)) ?? [];

    // The kinds of type the mixin fits, such as `class` or `struct`. Empty when it fits every kind.
    public List<string> TargetKinds => Properties.GetOrThrow<List<string>>(nameof(TargetKinds));

    // What the target must already provide, such as an interface it implements.
    public List<TypeName> Requirements => Properties.GetOrThrow<List<TypeName>>(nameof(Requirements));

    // The member signatures the target must provide, such as `func Clone() -> Self;`.
    public List<MixinRequirement> MemberRequirements =>
        Properties.GetOrDefault<List<MixinRequirement>>(nameof(MemberRequirements)) ?? [];

    // The interfaces the target gains by including the mixin.
    public List<TypeName> Implementations => Properties.GetOrThrow<List<TypeName>>(nameof(Implementations));

    public IEnumerable<AstNode> Members => Children.Skip(1);
}