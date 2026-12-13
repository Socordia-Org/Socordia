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

        cond = NegateCondition(cond);
        context.Builder.ForkIf(cond, (builder, block) => {
            BodyCompilation.ListenWithLocation(context with { Builder = builder }, node.Body);
        });

        if (node.ElseBlock.HasChildren)
        {
            BodyCompilation.ListenWithLocation(context, node.ElseBlock);
        }
    }

    public static Value NegateCondition(Value cond)
    {
        if (cond is CompareInst cmp)
        {
            cmp.Op = cmp.Op switch
            {
                CompareOp.Eq => CompareOp.Ne,
                CompareOp.Ne => CompareOp.Eq,
                CompareOp.Slt => CompareOp.Sge,
                CompareOp.Sle => CompareOp.Sgt,
                CompareOp.Sgt => CompareOp.Sle,
                CompareOp.Sge => CompareOp.Slt,
                CompareOp.Ult => CompareOp.Uge,
                CompareOp.Ugt => CompareOp.Ule,
                CompareOp.Ule => CompareOp.Ugt,
                CompareOp.Uge => CompareOp.Ult,
                _ => throw new NotSupportedException($"Unsupported comparison operator: {cmp.Op}")
            };
        }

        if (cond is ConstInt { BitSize: 1 } c)
        {
            return ConstInt.CreateI(c.Value == 0 ? 1 : 0);
        }

        return cond;
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, IfStatement node)
    {
        return false;
    }
}