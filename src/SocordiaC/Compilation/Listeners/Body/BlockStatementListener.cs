using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using SocordiaC.Compilation.Scoping;

namespace SocordiaC.Compilation.Listeners.Body;

// Compiles the statements of a block in order and stops at the first terminator, so the statements behind a return,
// throw, break or continue are not emitted into a block that already ended. Every block opens a scope, and the
// destructors of the variables declared in it run when the block is left normally.
public class BlockStatementListener : Listener<BodyCompilation, AstNode, Block>
{
    protected override void ListenToNode(BodyCompilation context, Block node)
    {
        // A finally block is kept even when the block already ended: its code has to run on the way out.
        var evenWhenTerminated = BodyCompilation.RunsOnTheWayOut(node);
        var blockScope = context.Scope.CreateChildScope();
        blockScope.IsBlockScope = true;
        var blockContext = context with { Scope = blockScope };

        foreach (var statement in node.Children.ToList())
        {
            // The guard also covers this call, but stopping here keeps the remaining statements out of the way of the
            // debug locations the loop would set for them.
            if (!evenWhenTerminated && BodyCompilation.IsTerminated(blockContext.Builder.Block))
            {
                return;
            }

            BodyCompilation.ListenWithLocation(blockContext, statement, evenWhenTerminated);
        }

        // A terminator has already run the cleanup for this scope on its way out.
        if (!BodyCompilation.IsTerminated(blockContext.Builder.Block))
        {
            ScopeCleanup.EmitScope(blockContext, blockScope);
        }
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, Block node)
    {
        return false;
    }
}
