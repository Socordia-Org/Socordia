using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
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
        var candidates = GetStaticMethodCandidates(node, args, context.Builder.Method.Definition.DeclaringType);
        if (candidates.Length == 0)
        {
            return false;
        }

        var method = candidates[0];
        CallInstruction = new CallInst(method, [.. args]);
        return true;
    }

    private bool CreatePrintCalls(BodyCompilation context, CallExpression node, IEnumerable<Value> args)
    {
        if (node.Callee.Name == "print")
        {
            var method = context.Driver.Compilation.Module.Resolver.FindMethod("System.Console::Write", [.. args]);
            CallInstruction = new CallInst(method, [.. args]);
            return true;
        }

        if (node.Callee.Name == "println")
        {
            var method = context.Driver.Compilation.Module.Resolver.FindMethod("System.Console::WriteLine", [.. args]);
            CallInstruction = new CallInst(method, [.. args]);
            return true;
        }

        return false;
    }

    private bool CreateStaticExternalCall(BodyCompilation context, CallExpression node, IEnumerable<Value> args)
    {
        // `Type::new(...)` and `Type::Function(...)`: the call happens on the type on the left of `::`.
        if (node.Parent is not BinaryOperatorExpression { Operator: "::" } access)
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

            CallInstruction = context.Builder.CreateNewObj(ctor, argList);
            return true;
        }

        var candidates = GetStaticMethodCandidates(node, argList, type);

        if (candidates.Length == 0)
        {
            node.AddError($"No matching static function '{node.Callee.Name}' on '{type}'");
            return true;
        }

        // Emitted right away, so the value belongs to the calling method.
        CallInstruction = context.Builder.CreateCall(candidates[0], argList);
        return true;
    }

    // `instance.Method(args)` calls the member on the instance, which is passed as the receiver.
    private bool CreateInstanceCall(BodyCompilation context, CallExpression node, IEnumerable<Value> args)
    {
        if (node.Parent is not BinaryOperatorExpression { Operator: "." } access)
        {
            return false;
        }

        var instance = Utils.CreateValue(access.Left, context);

        if (instance.ResultType is not TypeDef type)
        {
            return false;
        }

        var argList = args.ToArray();

        var candidates = type.Methods
            .Where(m => m.Name == node.Callee.Name && !m.IsStatic && !m.IsConstructor)
            .Where(m => m.ParamSig.Count == argList.Length + 1)
            .Where(m => m.ParamSig
                .Skip(1)
                .Zip(argList, (parameter, argument) => parameter.Type.IsAssignableTo(argument.ResultType))
                .All(matches => matches))
            .ToArray();

        if (candidates.Length == 0)
        {
            node.AddError($"No matching member '{node.Callee.Name}' on '{type.Name}'");
            return true;
        }

        var target = candidates[0];

        // A member of an interface has no body, so the call is always dispatched on the runtime type and the IR rejects
        // a direct call to an abstract method. A member of a class or a struct keeps the direct call.
        var dispatched = type.IsInterface || target.Attribs.HasFlag(MethodAttributes.Abstract);

        CallInstruction = dispatched
            ? context.Builder.CreateCallVirt(target, [instance, .. argList])
            : context.Builder.CreateCall(target, [instance, .. argList]);

        return true;
    }

    // The left side of `::` names a type, either plainly (`Box`) or qualified (`Lib.Box`).
    private static TypeDef? ResolveType(AstNode left, BodyCompilation context)
    {
        TypeName? name = left switch
        {
            Identifier identifier => new SimpleTypeName(identifier.Name),
            BinaryOperatorExpression { Operator: "." } qualified => new QualifiedTypeName(qualified),
            _ => null
        };

        if (name is null)
        {
            return null;
        }

        var containing = context.Builder.Method.Definition.DeclaringType;
        return Utils.GetTypeFromNode(name, containing) as TypeDef;
    }

    // A constructor's signature carries the receiver first, so one more parameter than arguments is expected.
    private static MethodDesc? FindConstructor(TypeDesc type, Value[] args)
    {
        return type.Methods
            .Where(m => m.IsConstructor && m.ParamSig.Count == args.Length + 1)
            .FirstOrDefault(m => m.ParamSig
                .Skip(1)
                .Zip(args, (parameter, argument) => parameter.Type.IsAssignableTo(argument.ResultType))
                .All(matches => matches));
    }

    private static MethodDesc[] GetStaticMethodCandidates(CallExpression node, IEnumerable<Value> args, TypeDesc type)
    {
        return type.Methods
            .Where(m => m.Name == node.Callee.Name && m.IsStatic)
            .Where(m => m.ParamSig.Count == node.Arguments.Count())
            .Where(m => m.ParamSig.Zip(
                args,
                (p, a) => p.Type.IsAssignableTo(a.ResultType)).All(x => x)).ToArray();
    }

    protected override bool ShouldListenToChildren(BodyCompilation context, CallExpression node)
    {
        return false;
    }
}