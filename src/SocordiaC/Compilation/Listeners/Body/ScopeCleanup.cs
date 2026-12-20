using System.Reflection;
using Cilica.AsmIO;
using Cilica.IR;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation.Listeners.Body;

// Calls the destructors of the variables declared in a scope when that scope ends. The calls run in reverse
// declaration order, and a reference value is checked for null before its destructor is called.
public static class ScopeCleanup
{
    public static void EmitScope(BodyCompilation context, Scope scope)
    {
        var variables = scope.Variables;
        for (var index = variables.Count - 1; index >= 0; index--)
        {
            EmitDestructorCall(context, variables[index]);
        }
    }

    // Cleans the scopes from the current one down to, but not including, the target scope.
    public static void EmitUntil(BodyCompilation context, Scope? target)
    {
        target ??= context.RootScope ?? context.Scope;

        for (var scope = context.Scope; scope is not null && !ReferenceEquals(scope, target); scope = scope.Parent)
        {
            if (scope.IsBlockScope)
            {
                EmitScope(context, scope);
            }
        }
    }

    public static void EmitUntilRoot(BodyCompilation context)
    {
        EmitUntil(context, context.RootScope);
    }

    private const string DestructorMethodName = "<dtor>";

    private static void EmitDestructorCall(BodyCompilation context, VariableScopeItem variable)
    {
        var type = variable.Type;
        var destructor = Utils.InstanceMethods(type).FirstOrDefault(method =>
            method.Name == DestructorMethodName && !method.IsStatic && !method.IsConstructor
            && Utils.AcceptsArgumentCount(method, 0, 1));

        if (destructor is null)
        {
            return;
        }

        var builder = context.Builder;
        Value receiver;
        Value? reference = null;

        if (variable.BoxField is { } boxField)
        {
            var box = builder.CreateLoad(variable.Slot);
            if (type.IsValueType)
            {
                receiver = builder.CreateFieldAddr(boxField, box);
            }
            else
            {
                reference = builder.CreateFieldLoad(boxField, box);
                receiver = reference;
            }
        }
        else if (type.IsValueType)
        {
            receiver = variable.Slot;
        }
        else
        {
            reference = builder.CreateLoad(variable.Slot);
            receiver = reference;
        }

        if (reference is null)
        {
            Call(context, destructor, type, receiver);
            return;
        }

        var invoke = builder.Method.CreateBlock();
        invoke.SetName("dtor");
        var done = builder.Method.CreateBlock();
        done.SetName("dtor_done");

        var isNull = builder.Emit(new CompareInst(CompareOp.Eq, reference, ConstNull.Create()));
        builder.Emit(new BranchInst(isNull, done, invoke));
        builder.SetPosition(invoke);
        Call(context, destructor, type, receiver);
        builder.Emit(new BranchInst(done));
        builder.SetPosition(done);
    }

    private static void Call(BodyCompilation context, MethodDesc destructor, TypeDesc type, Value receiver)
    {
        var dispatched = type.IsInterface || (!type.IsValueType && destructor.Attribs.HasFlag(MethodAttributes.Virtual));

        if (dispatched)
        {
            context.Builder.CreateCallVirt(destructor, receiver);
        }
        else
        {
            context.Builder.CreateCall(destructor, receiver);
        }
    }
}
