using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using SocordiaC.Compilation;

namespace SocordiaC.Compilation.Listeners;

// Members written directly in a class body belong to the class, just like the members of an `implement` block.
public class CollectClassMembersListener : Listener<Driver, AstNode, ClassDeclaration>
{
    protected override void ListenToNode(Driver context, ClassDeclaration node)
    {
        if (node is InterfaceDeclaration or StructDeclaration || node.GetType() != typeof(ClassDeclaration))
        {
            return;
        }

        if (Mappings.Types.TryGetValue(node, out var target))
        {
            CollectImplementationsListener.EmitMembers(target, MembersOf(node), context.Compilation);
        }
    }

    protected override bool ShouldListenToChildren(Driver context, ClassDeclaration node) => false;

    internal static IEnumerable<AstNode> MembersOf(ClassDeclaration node) =>
        node.Children.OfType<AstNode>().Where(member =>
            member is FunctionDefinition or IndexerDeclaration or PropertyDeclaration or EventDeclaration);
}

// A struct declares its members directly in its body as well.
public class CollectStructMembersListener : Listener<Driver, AstNode, StructDeclaration>
{
    protected override void ListenToNode(Driver context, StructDeclaration node)
    {
        if (Mappings.Types.TryGetValue(node, out var target))
        {
            CollectImplementationsListener.EmitMembers(target, CollectClassMembersListener.MembersOf(node),
                context.Compilation);
        }
    }

    protected override bool ShouldListenToChildren(Driver context, StructDeclaration node) => false;
}
