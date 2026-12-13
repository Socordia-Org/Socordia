using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;

namespace SocordiaC.Compilation.Listeners.Body;

public class ContinueListener : Listener<BodyCompilation, AstNode, ContinueStatement>
{
    protected override void ListenToNode(BodyCompilation context, ContinueStatement node)
    {
        if (context.Loops.Count == 0)
        {
            node.AddError("Continue is only in loops allowed");
            return;
        }

        // Continue goes to the next iteration of the innermost loop.
        context.Builder.SetBranch(context.Loops.Peek().Start);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, ContinueStatement node)
    {
        return false;
    }
}