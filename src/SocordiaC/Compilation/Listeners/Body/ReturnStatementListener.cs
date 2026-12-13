using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;

namespace SocordiaC.Compilation.Listeners.Body;

public class ReturnStatementListener : Listener<BodyCompilation, AstNode, ReturnStatement>
{
    protected override void ListenToNode(BodyCompilation context, ReturnStatement node)
    {
        // The return type is the type a `default` without one takes.
        var value = Utils.CreateValue(node.Value, context, expected: context.Method.ReturnType);

        // `none` means "no value". It is valid only in a function that returns none.
        var returnsNone = context.Method.ReturnType.Kind == PrimType.Void.Kind;
        if (value is Undef && returnsNone)
        {
            context.Builder.Emit(new ReturnInst());
            return;
        }

        if (value is Undef)
        {
            node.AddError("Cannot return none from a function that returns a value");

            // Keep the block terminated so verification reports only the error above.
            context.Builder.Emit(new ReturnInst(context.Builder.CreateDefaultOf(context.Method.ReturnType)));
            return;
        }

        // A conversion rule may return the raw number of its source unit; wrap it in the target unit.
        if (context.Method.ReturnType is TypeDef target && target.IsUnitType() && value.ResultType is TypeDef source
            && source != target && source.IsUnitType())
        {
            value = WrapRaw(context, value, target);
        }
        else if (value.ResultType != context.Method.ReturnType)
        {
            // A narrower number is widened and a value type is boxed, so a `-> i64` accepts an `i32` result.
            value = Utils.ConvertTo(value, context.Method.ReturnType, context);
        }

        context.Builder.Emit(new ReturnInst(value));
    }

    // Takes the raw value__ of a unit value and builds the target unit from it.
    internal static Value WrapRaw(BodyCompilation context, Value unitValue, TypeDef target)
    {
        var source = (TypeDef)unitValue.ResultType;
        var sourceField = source.Fields.Single(f => f.Name == "value__");
        var raw = context.Builder.CreateFieldLoad(sourceField, unitValue);

        return context.Builder.CreateNewObj(target.FindMethod(".ctor"), raw);
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, ReturnStatement node)
    {
        return false;
    }
}