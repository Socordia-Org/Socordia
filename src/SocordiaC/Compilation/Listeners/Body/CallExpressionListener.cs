using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;
using System.Reflection;

namespace SocordiaC.Compilation.Listeners.Body;

public class CallExpressionListener(bool shouldEmit) : Listener<BodyCompilation, AstNode, CallExpression>
{
    // The value of the call, or an instruction that still has to be emitted. Null when the call was reported as an
    // error, in which case the caller stands in `none`.
    public Value? CallInstruction;

    protected override void ListenToNode(BodyCompilation context, CallExpression node)
    {
        var args = node.Arguments.Select(arg => Utils.CreateValue(arg, context)).ToArray();

        // An argument that is itself a call is an instruction of its own, so it is attached to the block before the call
        // that reads its value. Without this the value stays unattached and the IR rejects it.
        foreach (var argument in args)
        {
            if (argument is Instruction { Block: null } instruction)
            {
                context.Builder.Emit(instruction);
            }
        }

        if (CreateStaticExternalCall(context, node, args))
        {
            return;
        }

        if (CreateInstanceCall(context, node, args))
        {
            return;
        }

        if (CreateStaticContainingTypeCalls(context, node, args))
        {
            return;
        }

        if (CreatePrintCalls(context, node, args))
        {
            return;
        }

        // Reported once, here. A name that exists but matches no overload is an argument mismatch; a name that
        // does not exist at all is an unknown function.
        var containing = context.Builder.Method.Definition.DeclaringType;
        var exists = containing.Methods.Any(m => m.Name == node.Callee.Name);
        node.AddError(exists
            ? $"No matching overload of '{node.Callee}' for the given argument types"
            : $"Function {node.Callee} not found");
    }

    protected override void AfterListenToNode(BodyCompilation context, CallExpression node)
    {
        if (CallInstruction is null)
        {
            // Already reported in ListenToNode; nothing to emit.
            return;
        }

        if (shouldEmit && CallInstruction is Instruction { Block: null } instruction)
        {
            context.Builder.Emit(instruction);
        }
    }

    private bool CreateStaticContainingTypeCalls(BodyCompilation context, CallExpression node, IEnumerable<Value> args)
    {
        var argList = args.ToArray();
        var candidates = GetStaticMethodCandidates(node, argList, context.Builder.Method.Definition.DeclaringType);

        // A free function of a referenced library stands in the `Globals` type of that library's namespace. The type of
        // the program is asked first, so its own function wins over one of a library with the same name.
        if (candidates.Length == 0)
        {
            candidates = GetReferencedFunctionCandidates(context, node, argList);
        }

        if (candidates.Length == 0)
        {
            return false;
        }

        var method = candidates[0];
        CallInstruction = context.Builder.CreateCall(method,
            Utils.ConvertArguments(method, argList, 0, context));
        return true;
    }

    // The static functions a referenced library brings stand in the `Globals` type of its namespace. Referenced types
    // are not part of the module being built, so they are asked from the resolver.
    private static MethodDesc[] GetReferencedFunctionCandidates(BodyCompilation context, CallExpression node,
        Value[] args)
    {
        var module = context.Driver.Compilation.Module;

        return Utils.ReferenceNamespacesFor(module)
            .Select(ns => module.Resolver.FindType($"{ns}.Globals"))
            .OfType<TypeDef>()
            .SelectMany(type => GetStaticMethodCandidates(node, args, type))
            .ToArray();
    }

    private bool CreatePrintCalls(BodyCompilation context, CallExpression node, IEnumerable<Value> args)
    {
        var argList = args.ToArray();

        if (node.Callee.Name == "print")
        {
            var method = context.Driver.Compilation.Module.Resolver.FindMethod("System.Console::Write", argList);
            CallInstruction = context.Builder.CreateCall(method,
                Utils.ConvertArguments(method, argList, 0, context));
            return true;
        }

        if (node.Callee.Name == "println")
        {
            var method = context.Driver.Compilation.Module.Resolver.FindMethod("System.Console::WriteLine", argList);
            CallInstruction = context.Builder.CreateCall(method,
                Utils.ConvertArguments(method, argList, 0, context));
            return true;
        }

        return false;
    }

    private bool CreateStaticExternalCall(BodyCompilation context, CallExpression node, IEnumerable<Value> args)
    {
        // `Type::new(...)` and `Type::Function(...)`: the call happens on the type on the left of `::`.
        if (node.Parent is not BinaryOperatorExpression { Operator: "::" } access || !ReferenceEquals(access.Right, node))
        {
            return false;
        }

        var type = ResolveType(access.Left, context);

        if (type is null)
        {
            access.AddError($"'{access.Left}' is not a type");
            return true;
        }

        var argList = args.ToArray();

        if (node.Callee.Name == "new")
        {
            var ctor = FindConstructor(type, argList);

            if (ctor is null)
            {
                // A value type has a default value even when it declares no parameterless constructor, so `T::new()`
                // is the same zeroed value as `default(T)`, which is what the runtime does for a struct.
                if (argList.Length == 0 && type.IsValueType)
                {
                    CallInstruction = context.Builder.CreateDefaultOf(type);
                    return true;
                }

                node.AddError($"No constructor of '{type}' matches the given arguments");
                return true;
            }

            CallInstruction = context.Builder.CreateNewObj(ctor,
                Utils.ConvertArguments(ctor, argList, 1, context));
            return true;
        }

        var candidates = GetStaticMethodCandidates(node, argList, type);

        if (candidates.Length == 0)
        {
            node.AddError($"No matching static function '{node.Callee.Name}' on '{type}'");
            return true;
        }

        // Emitted right away, so the value belongs to the calling method.
        var best = PickBest(candidates, argList.Select(a => a.ResultType).ToArray(), 0)!;

        CallInstruction = context.Builder.CreateCall(best,
            Utils.ConvertArguments(best, argList, 0, context));
        return true;
    }

    // `instance.Method(args)` calls the member on the instance, which is passed as the receiver.
    private bool CreateInstanceCall(BodyCompilation context, CallExpression node, IEnumerable<Value> args)
    {
        // The call has to be the right side of the dot: `a.b()` is `.`(a, b()). A call that is itself the left side
        // (`make().GetV()`) is not a member call on that result, and reading it as one recursed forever.
        if (node.Parent is not BinaryOperatorExpression { Operator: "." } access || !ReferenceEquals(access.Right, node))
        {
            return false;
        }

        var instance = Utils.CreateValue(access.Left, context);

        // A primitive carries the members of its runtime type, so `value.ToString()` is the `ToString` of `System.Int32`.
        var type = instance.ResultType as TypeDef ?? Utils.ImportRuntimeType(instance.ResultType, context);

        if (type is null)
        {
            // An array has no members of its own, so a name on it is reported here instead of as an unknown function.
            if (instance.ResultType is ArrayType or MDArrayType)
            {
                node.AddError($"An array has no member '{node.Callee.Name}'");
                return true;
            }

            return false;
        }

        var argList = args.ToArray();

        var candidates = type.Methods
            .Where(m => m.Name == node.Callee.Name && !m.IsStatic && !m.IsConstructor)
            .Where(m => Utils.AcceptsArgumentCount(m, argList.Length, 1))
            .Where(m => Utils.AcceptsArguments(m, argList, 1))
            .ToArray();

        if (candidates.Length == 0)
        {
            node.AddError($"No matching member '{node.Callee.Name}' on '{type.Name}'");
            return true;
        }

        var target = PickBest(candidates, argList.Select(a => a.ResultType).ToArray(), 1)!;

        // A member of a struct receives a managed pointer to the value instead of the value. A variable provides that
        // pointer directly; everything else is a copy, so it is written into a local the call can take the pointer of.
        if (type.IsValueType)
        {
            var storage = access.Left is Identifier receiver
                          && context.Scope.TryGet<ScopeItem>(receiver.Name, out var item)
                          && item is VariableScopeItem variable
                ? variable.Slot
                : Spill(context, type, instance);

            instance = storage;
        }

        // A member of an interface has no body, so the call is always dispatched on the runtime type and the IR rejects
        // a direct call to an abstract method. A member of a class or a struct keeps the direct call, unless it is
        // virtual: a call through `obj` has to reach the override, as it does in C#.
        var dispatched = type.IsInterface
            || (!type.IsValueType && target.Attribs.HasFlag(MethodAttributes.Virtual));

        // The receiver counts as the first parameter, so the arguments start after it.
        var converted = Utils.ConvertArguments(target, argList, 1, context);

        CallInstruction = dispatched
            ? context.Builder.CreateCallVirt(target, [instance, .. converted])
            : context.Builder.CreateCall(target, [instance, .. converted]);

        return true;
    }

    // Writes a value into a local of its own type and returns that local, so a member call can take its pointer.
    private static LocalSlot Spill(BodyCompilation context, TypeDesc type, Value value)
    {
        var storage = context.Method.Body!.CreateVar(type, Utils.GenerateIdentifier());

        context.Builder.CreateStore(storage, value);

        return storage;
    }

    // The left side of `::` names a type, either plainly (`Box`) or qualified (`Lib.Box`).
    private static TypeDef? ResolveType(AstNode left, BodyCompilation context) =>
        Utils.ResolveTypeName(left, context) as TypeDef;

    // A constructor's signature carries the receiver first, so one more parameter than arguments is expected.
    private static MethodDesc? FindConstructor(TypeDesc type, Value[] args)
    {
        var candidates = type.Methods
            .Where(m => m.IsConstructor)
            .Where(m => Utils.AcceptsArgumentCount(m, args.Length, 1))
            .Where(m => Utils.AcceptsArguments(m, args, 1))
            .ToArray();

        return PickBest(candidates, args.Select(a => a.ResultType).ToArray(), 1);
    }

    // Overload resolution: an overload whose parameters match the arguments exactly wins over one that only accepts them
    // through a conversion. Without that, `writer.Write(value)` would reach `Write(double)` for an `i32` argument,
    // because an `i32` converts to a `double` as well and the first overload of the type would be taken.
    private static MethodDesc? PickBest(MethodDesc[] candidates, TypeDesc[] arguments, int receiverCount)
    {
        if (candidates.Length == 0)
        {
            return null;
        }

        return candidates.FirstOrDefault(m => m.ParamSig
                   .Skip(receiverCount)
                   .Zip(arguments, (parameter, argument) => parameter.Type == argument)
                   .All(exact => exact))
               ?? candidates[0];
    }

    private static MethodDesc[] GetStaticMethodCandidates(CallExpression node, IReadOnlyList<Value> args, TypeDesc type)
    {
        return type.Methods
            .Where(m => m.Name == node.Callee.Name && m.IsStatic)
            .Where(m => Utils.AcceptsArgumentCount(m, args.Count, 0))
            .Where(m => Utils.AcceptsArguments(m, args, 0)).ToArray();
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, CallExpression node)
    {
        return false;
    }
}