using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.Compilation;

namespace SocordiaC.Compilation.Listeners.Body;

// The body runs once before the condition is first tested, then the loop repeats while the condition holds.
public class DoWhileStatementListener : Listener<BodyCompilation, AstNode, DoWhileStatement>
{
    protected override void ListenToNode(BodyCompilation context, DoWhileStatement node)
    {
        var entry = context.Builder.Block;

        var body = context.Builder.Method.CreateBlock();
        var condBlk = context.Builder.Method.CreateBlock();
        var after = context.Builder.Method.CreateBlock();
        body.SetName("body");
        condBlk.SetName("cond");
        after.SetName("after");

        // continue goes to the condition, so the test runs before the next iteration.
        context.Loops.Push(new LoopBranches(condBlk, after, node.Label)
        {
            TryDepth = context.Try.Depth,
            Scope = context.Scope
        });

        if (!BodyCompilation.IsTerminated(entry))
        {
            entry.SetBranch(body);
        }

        context.Builder.SetPosition(body);
        BodyCompilation.ListenWithLocation(context, node.Body);

        if (!BodyCompilation.IsTerminated(context.Builder.Block))
        {
            context.Builder.Block.SetBranch(condBlk);
        }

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

    protected override bool ShouldListenToChildren(BodyCompilation context, DoWhileStatement node)
    {
        return false;
    }
}