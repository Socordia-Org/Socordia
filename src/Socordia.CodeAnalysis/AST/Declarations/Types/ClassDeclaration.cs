using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class ClassDeclaration : Declaration
{
    public ClassDeclaration(string name, TypeName? baseType, List<TypeName> inheritances,
        List<AstNode> members, List<MixinReference>? includes = null,
        List<ParameterDeclaration>? primaryParameters = null)
    {
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(Implementations), inheritances);
        Properties.Set(nameof(BaseType), baseType);
        Properties.Set(nameof(Includes), includes);
        Properties.Set(nameof(PrimaryParameters), primaryParameters ?? []);
        Children.Add(members);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));

    public TypeName? BaseType => Properties.GetOrThrow<TypeName>(nameof(BaseType))!;

    public List<TypeName> Implementations => Properties.GetOrThrow<List<TypeName>>(nameof(Implementations));

    // The parameters of a primary constructor, written between the type's name and its body:
    // `class Point(x: i32)`. They become fields behind read-only properties, unless the parameter is `mut`.
    public List<ParameterDeclaration> PrimaryParameters =>
        Properties.GetOrDefault<List<ParameterDeclaration>>(nameof(PrimaryParameters)) ?? [];

    // The mixins the type includes, in the order they are written.
    public List<MixinReference> Includes =>
        Properties.GetOrDefault<List<MixinReference>>(nameof(Includes)) ?? [];
}