using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using Socordia.CodeAnalysis.AST.Expressions;
using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements.Loops;
using Socordia.Compilation;

namespace SocordiaC.Compilation.Listeners.Body;

public class ForStatementListener : Listener<BodyCompilation, AstNode, ForStatement>
{
    protected override void ListenToNode(BodyCompilation context, ForStatement node)
    {
        if (node.VarExpr is not Identifier variable)
        {
            node.AddError("A for loop needs a name for its value, for example `for x in 1..10`");
            return;
        }

        if (node.Arr is not BinaryOperatorExpression { Operator: ".." or "..<" } range)
        {
            node.AddError("A for loop needs a range, for example `for x in 1..10` or `for x in 1..<10`");
            return;
        }

        // `a..b` includes the upper bound, `a..<b` stops before it. The step keeps the direction, so a strict
        // comparison is the exclusive test in both directions: `3..<1` counts 3 and 2.
        var inclusive = range.Operator == "..";

        // Everything that can be rejected is checked before the blocks exist, so a rejected loop leaves no half-built
        // control flow graph behind.
        var from = Utils.CreateValue(range.Left, context);
        var to = Utils.CreateValue(range.Right, context);

        if (from.ResultType is not { } fromType || to.ResultType != fromType || !fromType.IsInt())
        {
            node.AddError("A for loop over a range needs integer bounds");
            return;
        }

        if (context.Scope.TryGet<ScopeItem>(variable.Name, out _))
        {
            variable.AddError($"The name '{variable.Name}' is already declared");
            return;
        }

        var body = context.Builder.Method.CreateBlock();
        var cond = context.Builder.Method.CreateBlock();
        var next = context.Builder.Method.CreateBlock();
        var after = context.Builder.Method.CreateBlock();
        cond.SetName("cond");
        body.SetName("body");
        next.SetName("next");
        after.SetName("after");

        var scope = context.Method.Body!;
        var slot = scope.CreateVar(fromType, variable.Name);
        var end = scope.CreateVar(fromType, Utils.GenerateIdentifier());
        var step = scope.CreateVar(fromType, Utils.GenerateIdentifier());

        context.Builder.CreateStore(slot, from);
        context.Builder.CreateStore(end, to);
        context.Builder.CreateStore(step, ConstInt.Create(fromType, 1));

        context.Scope.Add(new VariableScopeItem { Slot = slot, Name = variable.Name, IsMutable = true });

        // `3..1` counts down: the step becomes -1 when the first bound is past the second one. Comparing `x * step` with
        // `end * step` is the same test for both directions, so the loop needs no second body.
        var down = context.Builder.Method.CreateBlock();
        down.SetName("down");
        var ascending = context.Builder.CreateCmp(CompareOp.Sle, context.Builder.CreateLoad(slot),
            context.Builder.CreateLoad(end));

        context.Builder.Block.SetBranch(new BranchInst(ascending, cond, down));

        context.Builder.SetPosition(down);
        context.Builder.CreateStore(step, ConstInt.Create(fromType, -1));
        context.Builder.Block.SetBranch(cond);

        // continue goes through the step, so it does not repeat the same value. break leaves the loop.
        context.Loops.Push(new LoopBranches(next, after, node.Label));

        context.Builder.SetPosition(body);

        // A loop variable a lambda reads gets a new box in every iteration, holding the current value, so each lambda
        // keeps the value of its own iteration. The counter itself is not boxed.
        var bodyContext = context;
        if (context.CapturedNames.Contains(variable.Name))
        {
            var (box, valueField) = CapturedBoxes.Create(context, fromType, variable.Name);
            var iterationSlot = context.Method.Body!.CreateVar(box, variable.Name);
            context.Builder.CreateStore(iterationSlot, context.Builder.CreateNewObj(box.FindMethod(".ctor")!, []));
            context.Builder.CreateFieldStore(valueField, context.Builder.CreateLoad(iterationSlot),
                context.Builder.CreateLoad(slot));

            // The body gets its own scope, where the iteration's box shadows the counter of the same name.
            var bodyScope = context.Scope.CreateChildScope();
            bodyScope.Add(new VariableScopeItem
            {
                Slot = iterationSlot,
                Name = variable.Name,
                IsMutable = true,
                BoxField = valueField
            });
            bodyContext = context with { Scope = bodyScope };
        }

        BodyCompilation.ListenWithLocation(bodyContext, node.Body);

        if (!BodyCompilation.IsTerminated(context.Builder.Block))
        {
            context.Builder.Block.SetBranch(next);
        }

        context.Builder.SetPosition(next);
        context.Builder.CreateStore(slot,
            context.Builder.CreateAdd(context.Builder.CreateLoad(slot), context.Builder.CreateLoad(step)));
        context.Builder.Block.SetBranch(cond);

        context.Builder.SetPosition(cond);
        var running = context.Builder.CreateCmp(inclusive ? CompareOp.Sle : CompareOp.Slt,
            context.Builder.CreateMul(context.Builder.CreateLoad(slot), context.Builder.CreateLoad(step)),
            context.Builder.CreateMul(context.Builder.CreateLoad(end), context.Builder.CreateLoad(step)));

        cond.SetBranch(new BranchInst(running, body, after));

        context.Builder.SetPosition(after);
        context.Loops.Pop();
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, ForStatement node)
    {
        return false;
    }
}
