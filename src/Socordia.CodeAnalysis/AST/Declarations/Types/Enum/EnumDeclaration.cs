using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

public class EnumDeclaration : Declaration
{
    public EnumDeclaration(string name, TypeName baseType, List<EnumMemberDeclaration> members,
        List<MixinReference>? includes = null)
    {
        Properties.Set(nameof(Name), name);
        Properties.Set(nameof(Includes), includes ?? []);
        Children.Add(baseType);
        Children.Add(members);
    }

    public string Name => Properties.GetOrThrow<string>(nameof(Name));
    public TypeName BaseType => Children.OfType<TypeName>().First();
    public List<MixinReference> Includes => Properties.GetOrThrow<List<MixinReference>>(nameof(Includes));
}