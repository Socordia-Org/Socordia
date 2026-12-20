using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;

namespace SocordiaC.Compilation.Listeners.Body;

public class BreakListener : Listener<BodyCompilation, AstNode, BreakStatement>
{
    protected override void ListenToNode(BodyCompilation context, BreakStatement node)
    {
        var loop = context.FindLoop(node.Label);
        if (loop is null)
        {
            node.AddError(node.Label is null
                ? "Break is only in loops allowed"
                : $"No enclosing loop is labeled '{node.Label}'");
            return;
        }

        // Break leaves the chosen loop, continuing after it. Scopes opened inside the loop end on the way out.
        ScopeCleanup.EmitUntil(context, loop.Scope);
        context.Try.JumpTo(context, loop.After, loop.TryDepth);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, BreakStatement node)
    {
        return false;
    }
}