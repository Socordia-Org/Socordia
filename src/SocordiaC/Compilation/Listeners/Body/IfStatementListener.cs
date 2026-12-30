using Cilica.AsmIO;
using Socordia.Semantics.Binding;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.Compilation;

namespace SocordiaC.Compilation.Listeners.Body;

public class IfStatementListener : Listener<BodyCompilation, AstNode, IfStatement>
{
    // The condition and the true branch share a scope, so a pattern binding in the condition is visible in the branch
    // and gone after the if. The else branch and the code after the if use the outer scope.
    protected override void ListenToNode(BodyCompilation context, IfStatement node)
    {
        var ifScope = context.Scope.CreateChildScope();
        var conditionContext = context with
        {
            Scope = ifScope,
            AllowPatternBindings = true
        };
        var thenContext = conditionContext with { AllowPatternBindings = false };

        var cond = Utils.CreateValue(node.Condition, conditionContext);

        // A value that is not a bool is accepted when it has an implicit conversion to bool, such as an option or a
        // result. Without one, the condition is reported as before.
        if (cond.ResultType.ToString() != "bool")
        {
            if (ConversionRules.FindUserConversion(cond.ResultType, PrimType.Bool, allowExplicit: false) is not null)
            {
                cond = Utils.ConvertTo(cond, PrimType.Bool, conditionContext);
            }
        }

        cond.EnsureType<bool>(node.Condition);

        // A condition known at compile time keeps only the branch that runs. The other branch is never compiled.
        // Bool constants are created at byte width, so the test is on the constant itself, not its bit size.
        if (cond is ConstInt known)
        {
            var taken = known.Value != 0 ? node.Body : node.ElseBlock;
            if (taken.HasChildren)
            {
                BodyCompilation.ListenWithLocation(known.Value != 0 ? thenContext : context, taken);
            }

            return;
        }

        // A call condition is an instruction of its own, so it is attached to the block that tests it.
        if (cond is Instruction { Block: null } condition)
        {
            cond = context.Builder.Emit(condition);
        }

        var entry = context.Builder.Block;
        var thenBlock = context.Builder.Method.CreateBlock();
        var afterBlock = context.Builder.Method.CreateBlock();
        thenBlock.SetName("then");
        afterBlock.SetName("after");

        // The else gets a block of its own. Sharing the block after the if with the else body would let a then branch
        // that falls through run the else body before reaching the code after the if.
        var elseBlock = node.ElseBlock.HasChildren ? context.Builder.Method.CreateBlock() : null;
        elseBlock?.SetName("else");

        entry.SetBranch(new BranchInst(cond, thenBlock, elseBlock ?? afterBlock));

        context.Builder.SetPosition(thenBlock);
        BodyCompilation.ListenWithLocation(thenContext, node.Body);

        // A branch that already ended its block must not get a second branch. A nested if leaves the builder in the
        // block that follows it, so the check is on the block the builder is in, not on the one it started in.
        var thenEnd = context.Builder.Block;
        var thenTerminated = BodyCompilation.IsTerminated(thenEnd);
        if (!thenTerminated)
        {
            thenEnd.SetBranch(afterBlock);
        }

        if (elseBlock is null)
        {
            context.Builder.SetPosition(afterBlock);

            return;
        }

        context.Builder.SetPosition(elseBlock);
        BodyCompilation.ListenWithLocation(context, node.ElseBlock);

        var elseEnd = context.Builder.Block;
        var elseTerminated = BodyCompilation.IsTerminated(elseEnd);
        if (!elseTerminated)
        {
            elseEnd.SetBranch(afterBlock);
        }

        context.Builder.SetPosition(afterBlock);

        // Neither branch reaches the code after the if, so no branch points at that block. It still needs a terminator,
        // and a return of the default value is the one that can never run.
        if (thenTerminated && elseTerminated)
        {
            context.Builder.Emit(UnreachableReturn(context));
        }
    }

    private static ReturnInst UnreachableReturn(BodyCompilation context)
    {
        var returnType = RuntimeAsync.EffectiveReturnType(context.Method);

        return returnType == PrimType.Void
            ? new ReturnInst()
            : new ReturnInst(context.Builder.CreateDefaultOf(returnType));
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, IfStatement node)
    {
        return false;
    }
}