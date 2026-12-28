using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

// implement <Target> { <members> } adds members to an existing type. Used for extension methods.
public class ImplementationDeclaration : Declaration
{
    public ImplementationDeclaration(TypeName target, List<AstNode> members, List<MixinReference>? includes = null,
        List<TypeName>? withTypes = null)
    {
        Children.Add(target);
        Children.Add(members);
        Properties.Set(nameof(Includes), includes);
        Properties.Set(nameof(WithTypes), withTypes);
    }

    // The items of `implement <Target> with <Items> { ... }`: type names and type ranges, or empty without `with`.
    public List<TypeName> WithTypes =>
        Properties.GetOrDefault<List<TypeName>>(nameof(WithTypes)) ?? [];

    public TypeName Target => (TypeName)Children[0];
    public IEnumerable<AstNode> Members => Children.Skip(1);

    // The mixins this block adds to the type, as in `implement Point includes Equality;`.
    public List<MixinReference> Includes =>
        Properties.GetOrDefault<List<MixinReference>>(nameof(Includes)) ?? [];

    // The `for` kinds of the included mixins, filled in when the mixins are applied to a type of another assembly.
    public List<MixinTargetKinds> MixinTargets
    {
        get
        {
            var targets = Properties.GetOrDefault<List<MixinTargetKinds>>(nameof(MixinTargets));

            if (targets is null)
            {
                targets = [];
                Properties.Set(nameof(MixinTargets), targets);
            }

            return targets;
        }
    }
}