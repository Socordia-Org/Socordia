using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using SocordiaC.Compilation;

namespace SocordiaC.Compilation.Listeners;

// A struct declares its members directly in its body as well.
public class CollectStructMembersListener : Listener<Driver, AstNode, StructDeclaration>
{
    protected override void ListenToNode(Driver context, StructDeclaration node)
    {
        if (Mappings.Types.TryGetValue(node, out var target))
        {
            CollectImplementationsListener.EmitMembers(context, target, CollectClassMembersListener.MembersOf(node),
                context.Compilation);
            CollectClassMembersListener.QueueStaticInitializers(context, node, target);
        }
    }

    // A class nested in a struct is a child of it, so the walk goes into the children to reach its members.
    protected override bool ShouldListenToChildren(Driver context, StructDeclaration node) => true;
}
