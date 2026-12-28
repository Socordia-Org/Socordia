using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;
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
            CollectImplementationsListener.EmitMembers(context, target, MembersOf(node), context.Compilation);
            QueueStaticInitializers(context, node, target);
        }
    }

    // A static field with an initializer is written in the type's static constructor, as a global variable is. The
    // literal ones are recorded directly; the others are compiled with the constructor. Structs queue theirs too.
    internal static void QueueStaticInitializers(Driver context, AstNode node, TypeDef target)
    {
        foreach (var variable in node.Children.OfType<VariableStatement>())
        {
            if (!variable.HasModifier(Modifier.Static) || variable.Initializer is null or EmptyNode)
            {
                continue;
            }

            var field = target.Fields.Single(f => f.Name == variable.Name);

            if (variable.Initializer is LiteralNode literal && Utils.TryCreateLiteral(literal.Value, out var value))
            {
                context.GlobalInitializers.Add((field, value!));
            }
            else
            {
                context.GlobalInitializerNodes.Add((field, variable));
            }
        }
    }

    // A class nested in another class is a child of it, so the walk goes into the children to reach it.
    protected override bool ShouldListenToChildren(Driver context, ClassDeclaration node) => true;

    internal static IEnumerable<AstNode> MembersOf(ClassDeclaration node) =>
        node.Children.OfType<AstNode>().Where(member =>
            member is FunctionDefinition or IndexerDeclaration or PropertyDeclaration or EventDeclaration);
}
