using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.Compilation;

namespace SocordiaC.Compilation.Listeners.Body;

public class IfStatementListener : Listener<BodyCompilation, AstNode, IfStatement>
{
    protected override void ListenToNode(BodyCompilation context, IfStatement node)
    {
        var cond = Utils.CreateValue(node.Condition, context);
        cond.EnsureType<bool>(node.Condition);

        // A condition known at compile time keeps only the branch that runs. The other branch is never compiled.
        // Bool constants are created at byte width, so the test is on the constant itself, not its bit size.
        if (cond is ConstInt known)
        {
            var taken = known.Value != 0 ? node.Body : node.ElseBlock;
            if (taken.HasChildren)
            {
                BodyCompilation.ListenWithLocation(context, taken);
            }

            return;
        }

        // A call condition is an instruction of its own, so it is attached to the block that tests it.
        if (cond is Instruction { Block: null } condition)
        {
            cond = context.Builder.Emit(condition);
        }

        context.Builder.ForkIf(cond, (builder, block) => {
            BodyCompilation.ListenWithLocation(context with { Builder = builder }, node.Body);
        });

        if (node.ElseBlock.HasChildren)
        {
            BodyCompilation.ListenWithLocation(context, node.ElseBlock);
        }
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, IfStatement node)
    {
        return false;
    }
}