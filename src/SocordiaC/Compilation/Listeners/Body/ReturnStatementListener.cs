using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;

namespace SocordiaC.Compilation.Listeners.Body;

public class ReturnStatementListener : Listener<BodyCompilation, AstNode, ReturnStatement>
{
    protected override void ListenToNode(BodyCompilation context, ReturnStatement node)
    {
        if (context.Iterator is { } iterator)
        {
            node.AddError("'return' cannot be used in an iterator function; use 'yield break'");
            iterator.EmitYieldBreak(context);
            return;
        }

        // An async method returns the generic argument of Task<T>/ValueTask<T>, or nothing for Task/ValueTask.
        var returnType = RuntimeAsync.EffectiveReturnType(context.Method);
        var isAsync = RuntimeAsync.IsRuntimeAsync(context.Method);

        // The return type is the type a `default` without one takes. A bare `return;` has no value expression.
        var value = node.Value is EmptyNode
            ? new Undef(PrimType.Void)
            : Utils.CreateValue(node.Value, context, expected: returnType);

        // `none` means "no value". It is valid only in a function that returns none.
        var returnsNone = returnType.Kind == PrimType.Void.Kind;
        if (returnsNone && node.Value is DefaultLiteral && !context.IsExpressionBody)
        {
            node.AddError("Cannot return a value from a function that returns none");
            context.Builder.Emit(new ReturnInst());
            return;
        }

        if (value is Undef && returnsNone)
        {
            EmitReturn(context, null, returnType);
            return;
        }

        if (value is Undef)
        {
            node.AddError(isAsync
                ? "An async function returning Task<T> or ValueTask<T> must return a value"
                : "Cannot return none from a function that returns a value");

            // Keep the block terminated so verification reports only the error above.
            context.Builder.Emit(new ReturnInst(context.Builder.CreateDefaultOf(returnType)));
            return;
        }

        if (returnsNone)
        {
            // An expression-bodied `none` function evaluates its expression for its effect and drops the value. An
            // explicit `return value;` is a type error.
            if (context.IsExpressionBody)
            {
                if (value is Instruction { Block: null } effect)
                {
                    context.Builder.Emit(effect);
                }

                EmitReturn(context, null, returnType);
                return;
            }

            node.AddError(isAsync
                ? "An async function returning Task or ValueTask cannot return a value"
                : "Cannot return a value from a function that returns none");
            context.Builder.Emit(new ReturnInst());
            return;
        }

        // A conversion rule may return the raw number of its source unit; wrap it in the target unit.
        if (returnType is TypeDef target && target.IsUnitType() && value.ResultType is TypeDef source
            && source != target && source.IsUnitType())
        {
            value = WrapRaw(context, value, target);
        }
        else if (value.ResultType != returnType)
        {
            // A narrower number is widened and a value type is boxed, so a `-> i64` accepts an `i32` result.
            value = Utils.ConvertTo(value, returnType, context);
        }

        EmitReturn(context, value, returnType);
    }

    // A return inside a try statement, a catch handler or a finally block leaves the region instead of returning, so the
    // finally blocks on the way run first. Everywhere else it is a plain return.
    private static void EmitReturn(BodyCompilation context, Value? value, TypeDesc returnType)
    {
        if (context.Try.IsInside)
        {
            context.Try.Return(context, value, returnType);
            return;
        }

        // Evaluate the returned value before the destructors of the scopes being left run.
        if (value is Instruction { Block: null } instruction)
        {
            value = context.Builder.Emit(instruction);
        }

        ScopeCleanup.EmitUntilRoot(context);
        context.Builder.Emit(value is null ? new ReturnInst() : new ReturnInst(value));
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