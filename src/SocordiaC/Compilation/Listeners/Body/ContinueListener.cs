using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;

namespace SocordiaC.Compilation.Listeners.Body;

public class ContinueListener : Listener<BodyCompilation, AstNode, ContinueStatement>
{
    protected override void ListenToNode(BodyCompilation context, ContinueStatement node)
    {
        var loop = context.FindLoop(node.Label);
        if (loop is null)
        {
            node.AddError(node.Label is null
                ? "Continue is only in loops allowed"
                : $"No enclosing loop is labeled '{node.Label}'");
            return;
        }

        // Continue goes to the next iteration of the chosen loop. Scopes opened inside the loop end on the way out.
        ScopeCleanup.EmitUntil(context, loop.Scope);
        context.Try.JumpTo(context, loop.Start, loop.TryDepth);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, ContinueStatement node)
    {
        return false;
    }
}