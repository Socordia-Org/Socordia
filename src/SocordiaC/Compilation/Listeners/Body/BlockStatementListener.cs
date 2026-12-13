using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;

namespace SocordiaC.Compilation.Listeners.Body;

// Compiles the statements of a block in order and stops at the first terminator, so the statements behind a return,
// throw, break or continue are not emitted into a block that already ended.
public class BlockStatementListener : Listener<BodyCompilation, AstNode, Block>
{
    protected override void ListenToNode(BodyCompilation context, Block node)
    {
        // A finally block is kept even when the block already ended: its code has to run on the way out.
        var evenWhenTerminated = BodyCompilation.RunsOnTheWayOut(node);

        foreach (var statement in node.Children.ToList())
        {
            // The guard also covers this call, but stopping here keeps the remaining statements out of the way of the
            // debug locations the loop would set for them.
            if (!evenWhenTerminated && BodyCompilation.IsTerminated(context.Builder.Block))
            {
                return;
            }

            BodyCompilation.ListenWithLocation(context, statement, evenWhenTerminated);
        }
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, Block node)
    {
        return false;
    }
}
