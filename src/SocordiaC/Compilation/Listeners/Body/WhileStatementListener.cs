using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.Compilation;

namespace SocordiaC.Compilation.Listeners.Body;

public class WhileStatementListener : Listener<BodyCompilation, AstNode, WhileStatement>
{
    protected override void ListenToNode(BodyCompilation context, WhileStatement node)
    {
        var entry = context.Builder.Block;

        var body = context.Builder.Method.CreateBlock();
        var condBlk = context.Builder.Method.CreateBlock();
        var after = context.Builder.Method.CreateBlock();
        condBlk.SetName("cond");
        body.SetName("body");
        after.SetName("after");

        // continue re-tests the condition, break leaves the loop.
        context.Loops.Push(new LoopBranches(condBlk, after, node.Label)
        {
            TryDepth = context.Try.Depth,
            Scope = context.Scope
        });

        context.Builder.SetPosition(body);
        BodyCompilation.ListenWithLocation(context, node.Body);

        // A break or continue inside the body already ends the block, so no second branch may be added.
        if (!BodyCompilation.IsTerminated(context.Builder.Block))
        {
            context.Builder.Block.SetBranch(condBlk);
        }

        if (!BodyCompilation.IsTerminated(entry))
        {
            entry.SetBranch(condBlk);
        }

        // The condition must be evaluated inside the cond block, so the branch uses a value that block dominates.
        context.Builder.SetPosition(condBlk);
        var cond = Utils.ConditionValue(Utils.CreateValue(node.Condition, context), context);
        cond.EnsureType<bool>(node.Condition);

        // A call condition is an instruction of its own, so it is attached to the block that tests it.
        if (cond is Instruction { Block: null } condition)
        {
            cond = context.Builder.Emit(condition);
        }

        // A logical operator in the condition adds blocks, so the branch leaves from the block that is current now.
        context.Builder.Block.SetBranch(new BranchInst(cond, body, after));

        context.Loops.Pop();
        context.Builder.SetPosition(after);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, WhileStatement node)
    {
        return false;
    }
}