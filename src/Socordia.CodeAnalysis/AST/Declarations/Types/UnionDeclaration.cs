using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class UnionDeclaration : Declaration
{
    public UnionDeclaration(string name, List<TypeName> caseTypes, List<AstNode>? members = null,
        bool isMemoryUnion = false, List<MixinReference>? includes = null, List<string>? typeParameters = null,
        List<GenericConstraintClause>? genericConstraints = null)
    {
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(IsMemoryUnion), isMemoryUnion);
        Properties.Set(nameof(Includes), includes ?? []);
        Properties.Set(nameof(TypeParameters), typeParameters ?? []);
        Properties.Set(nameof(GenericConstraints), genericConstraints ?? []);
        Children.Add(caseTypes);
        if (members is not null)
            Children.Add(members);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));

    // The type parameters written as `union Name<T, U>`, in order; empty for a union that is not generic.
    public List<string> TypeParameters => Properties.GetOrThrow<List<string>>(nameof(TypeParameters));

    public List<GenericConstraintClause> GenericConstraints =>
        Properties.GetOrThrow<List<GenericConstraintClause>>(nameof(GenericConstraints));

    public List<MixinReference> Includes =>
        Properties.GetOrDefault<List<MixinReference>>(nameof(Includes)) ?? [];

    // True for the C-style declaration with fields in braces (`union Color { let value: u32 = 0; }`), where the
    // fields overlap in memory. False for the type union `union Shape(Circle, Square);`.
    public bool IsMemoryUnion => Properties.GetOrDefault<bool>(nameof(IsMemoryUnion));

    // The existing types whose values the union holds: `union Content(string, object)`.
    public IEnumerable<TypeName> CaseTypes => Children.OfType<TypeName>();

    // The fields of a memory union.
    public IEnumerable<VariableStatement> Members => Children.OfType<VariableStatement>();
}