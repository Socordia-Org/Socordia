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
        // `raise Type::Event(value);` is the `::` operator with the call on its right. It raises a static event, whose
        // field belongs to the type and has no receiver.
        var isStatic = node.Expression is BinaryOperatorExpression { Operator: "::" };
        var access = node.Expression as BinaryOperatorExpression;
        var call = isStatic ? access!.Right as CallExpression : node.Expression as CallExpression;

        if (call is null || !TryEventName(context, call, isStatic ? access!.Left : null,
                out var eventName, out var staticOwner))
        {
            node.Expression.AddError("'raise' needs the call of an event, such as `raise Changed(value);`");
            return;
        }

        FieldDesc? field;
        Value? self = null;

        if (isStatic)
        {
            field = staticOwner is TypeDef staticType
                ? Utils.FindFieldInHierarchy(staticType, "<" + eventName + ">k__BackingField")
                : null;
        }
        else
        {
            self = context.Method.Body!.Args[0];
            var owner = self.ResultType is ByrefType byRef ? byRef.ElemType : self.ResultType;
            field = owner is TypeDefOrSpec ownerType
                ? Utils.FindFieldInHierarchy(ownerType, "<" + eventName + ">k__BackingField")
                : null;
        }

        if (field is null)
        {
            node.Expression.AddError($"'{eventName}' is not an event of this type");
            return;
        }

        // The delegate is read once, into a local, so handlers that change the subscriptions during the raise do not
        // change the list that is being called. A static field has no receiver to read it from.
        var snapshot = context.Method.Body!.CreateVar(field.Type, Utils.GenerateIdentifier());
        context.Builder.CreateStore(snapshot, context.Builder.CreateFieldLoad(field, self!));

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

    // The event a raised call names: `Changed` for an event of this type, or `Type::Changed` for a static event, with
    // the type on the left of `::` as the owner.
    private static bool TryEventName(BodyCompilation context, CallExpression call, AstNode? ownerNode,
        out string eventName, out TypeDesc? owner)
    {
        eventName = string.Empty;
        owner = null;

        if (call.Children.First is not Identifier name)
            return false;

        eventName = name.Name;

        // A static event names its type on the left of `::`, which is resolved here; an instance event has no owner node.
        if (ownerNode is null)
            return true;

        owner = Utils.ResolveTypeName(ownerNode, context);
        return owner is not null;
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, RaiseStatement node) => false;
}
