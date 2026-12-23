using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.Macros;

namespace SocordiaC.Compilation.Listeners.Body;

// A typed macro call survives the expansion before type checking. Here, in the body compilation, the expansion is
// done, and the resulting statements are compiled in place of the call.
public class TypedMacroListener : Listener<BodyCompilation, AstNode, MacroCallExpression>
{
    protected override void ListenToNode(BodyCompilation context, MacroCallExpression node)
    {
        var expander = context.Driver.Macros;
        if (expander is null)
        {
            node.AddError($"Typed macro '{node.Callee.Name}' cannot be expanded: no macro table is available");
            return;
        }

        // The expanded statements come from a detached template. They are placed in the call's parent, so they have a
        // parent and a root for the scope lookups, and they take the call's place in order.
        var argumentTypes = new Dictionary<string, MacroTypeInfo>();
        var arguments = node.Arguments.ToList();
        var names = expander.ParameterNames(node.Callee.Name);
        for (var i = 0; i < arguments.Count && i < names.Count; i++)
        {
            argumentTypes[names[i]] = MacroTypeContext.From(Utils.TypeOf(arguments[i], context));
        }

        var parent = node.Parent!;
        var index = parent.Children.ToList().IndexOf(node);
        var errorsBefore = context.Driver.Messages.Count;
        var statements = expander.ExpandTypedBody(node, argumentTypes);
        if (statements is null)
        {
            if (context.Driver.Messages.Count == errorsBefore)
            {
                node.AddError($"Macro '{node.Callee.Name}' has no expansion for these argument types.");
            }

            statements = [new EmptyNode()];
        }

        parent.Children.Remove(node);
        for (var i = 0; i < statements.Count; i++)
        {
            parent.Children.Insert(index + i, statements[i]);
        }

        foreach (var statement in statements)
        {
            BodyCompilation.ListenWithLocation(context, statement);
        }
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, MacroCallExpression node)
    {
        return false;
    }
}
