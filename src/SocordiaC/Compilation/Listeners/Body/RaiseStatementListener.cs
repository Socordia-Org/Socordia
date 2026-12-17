using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;

namespace SocordiaC.Compilation.Listeners.Body;

// `raise Changed(value);` calls the delegate that the event field holds. The field is read once into a local, so the
// call sees the handlers at the time of the raise. Without a subscriber the field is null, and nothing runs, including
// the arguments, which are evaluated only when there is a handler to call.
public class RaiseStatementListener : Listener<BodyCompilation, AstNode, RaiseStatement>
{
    protected override void ListenToNode(BodyCompilation context, RaiseStatement node)
    {
        if (node.Expression is not CallExpression { Children.First: Identifier callee } call)
        {
            node.Expression.AddError("'raise' needs the call of an event, such as `raise Changed(value);`");
            return;
        }

        var self = context.Method.Body!.Args[0];
        var owner = self.ResultType is ByrefType byRef ? byRef.ElemType : self.ResultType;
        var field = owner is TypeDefOrSpec ownerType
            ? Utils.FindFieldInHierarchy(ownerType, "<" + callee.Name + ">k__BackingField")
            : null;

        if (field is null)
        {
            node.Expression.AddError($"'{callee.Name}' is not an event of this type");
            return;
        }

        // The delegate is read once, into a local, so handlers that change the subscriptions during the raise do not
        // change the list that is being called.
        var snapshot = context.Method.Body!.CreateVar(field.Type, Utils.GenerateIdentifier());
        context.Builder.CreateStore(snapshot, context.Builder.CreateFieldLoad(field, self));

        var invoke = context.Builder.Method.CreateBlock();
        var done = context.Builder.Method.CreateBlock();

        // A null delegate has no handler, so the block that calls it is skipped, and the arguments are not evaluated.
        var noHandler = context.Builder.Emit(new CompareInst(CompareOp.Eq, context.Builder.CreateLoad(snapshot),
            ConstNull.Create()));
        context.Builder.Emit(new BranchInst(noHandler, done, invoke));

        context.Builder.SetPosition(invoke);
        var invokeMethod = field.Type.FindMethod("Invoke");
        var arguments = call.Children.Skip(1)
            .OfType<AstNode>()
            .Select((argument, index) => Utils.CreateValue(argument, context,
                expected: invokeMethod.ParamSig[index + 1].Type))
            .ToArray();
        context.Builder.CreateCallVirt(invokeMethod, [context.Builder.CreateLoad(snapshot), .. arguments]);
        context.Builder.Emit(new BranchInst(done));

        context.Builder.SetPosition(done);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, RaiseStatement node) => false;
}
