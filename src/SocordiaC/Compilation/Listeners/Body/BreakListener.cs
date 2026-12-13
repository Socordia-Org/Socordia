using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;

namespace SocordiaC.Compilation.Listeners.Body;

public class BreakListener : Listener<BodyCompilation, AstNode, BreakStatement>
{
    protected override void ListenToNode(BodyCompilation context, BreakStatement node)
    {
        if (context.Loops.Count == 0)
        {
            node.AddError("Break is only in loops allowed");
            return;
        }

        // Break leaves the innermost loop, continuing after it.
        context.Builder.SetBranch(context.Loops.Peek().After);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, BreakStatement node)
    {
        return false;
    }
}