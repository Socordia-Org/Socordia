using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.CodeAnalysis.AST.Declarations;

// implement <Target> { <members> } adds members to an existing type. Used for extension methods.
public class ImplementationDeclaration : Declaration
{
    public ImplementationDeclaration(TypeName target, List<AstNode> members)
    {
        Children.Add(target);
        Children.Add(members);
    }

    public TypeName Target => (TypeName)Children[0];
    public IEnumerable<AstNode> Members => Children.Skip(1);
}
