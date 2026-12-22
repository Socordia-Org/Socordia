using Cilica.AsmIO;
using Cilica.IR;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.Semantics.Binding;
using SocordiaC.Compilation.Listeners.Body;
using System.Collections.Immutable;
using System.Reflection;

namespace SocordiaC.Compilation;

// Runtime async (.NET 11): a method marked with MethodImplAttributes.Async returns Task/ValueTask and uses the
// runtime's suspension ABI. Awaiting inside such a method calls System.Runtime.CompilerServices.AsyncHelpers.Await.
public static class RuntimeAsync
{
    public const MethodImplAttributes AsyncMethodImpl = MethodImplAttributes.Async;

    public static bool IsRuntimeAsync(MethodDef method) => (method.ImplAttribs & AsyncMethodImpl) != 0;

    public static bool IsTaskOrValueTask(TypeDesc type, out TypeDesc resultType, out bool isGeneric)
    {
        resultType = PrimType.Void;
        isGeneric = type.GenericParams.Count > 0;

        if (type.Namespace != "System.Threading.Tasks"
            || TypeNameSyntax.StripArity(type.Name) is not ("Task" or "ValueTask"))
        {
            return false;
        }

        if (isGeneric && type.GenericParams.Count == 1)
        {
            resultType = type.GenericParams[0];
            return true;
        }

        return !isGeneric;
    }

    public static bool IsAwaitable(TypeDesc type, out TypeDesc resultType, out bool isGeneric)
    {
        if (IsTaskOrValueTask(type, out resultType, out isGeneric))
        {
            return true;
        }

        resultType = PrimType.Void;
        isGeneric = type.GenericParams.Count > 0;

        if (type.Namespace != "System.Runtime.CompilerServices"
            || TypeNameSyntax.StripArity(type.Name) is not ("ConfiguredTaskAwaitable" or "ConfiguredValueTaskAwaitable"))
        {
            return false;
        }

        if (isGeneric && type.GenericParams.Count == 1)
        {
            resultType = type.GenericParams[0];
            return true;
        }

        return !isGeneric;
    }

    public static bool TryGetResultType(TypeDesc returnType, out TypeDesc resultType)
    {
        resultType = PrimType.Void;
        return IsTaskOrValueTask(returnType, out resultType, out _);
    }

    // The value an async method's `return` carries: the generic argument of Task<T>/ValueTask<T>, or nothing for
    // Task/ValueTask. Non-async methods keep their declared return type.
    public static TypeDesc EffectiveReturnType(MethodDef method) =>
        IsRuntimeAsync(method) && TryGetResultType(method.ReturnType, out var resultType)
            ? resultType
            : method.ReturnType;

    public static Value CreateAwait(AwaitExpression awaitExpression, BodyCompilation compilation)
    {
        var operand = Utils.CreateValue(awaitExpression.Operand, compilation);
        if (operand is Instruction { Block: null } instruction)
        {
            compilation.Builder.Emit(instruction);
        }

        var operandType = operand.ResultType;
        if (!IsAwaitable(operandType, out var resultType, out var isGeneric))
        {
            awaitExpression.AddError(
                $"Cannot await a value of type '{operandType.Name}'; only Task, ValueTask or a configured awaitable can be awaited");
            return new Undef(PrimType.Void);
        }

        var helpers = compilation.Builder.Resolver.Import(typeof(System.Runtime.CompilerServices.AsyncHelpers));
        var definition = FindAwaitDefinition(helpers, operandType, isGeneric);
        if (definition is null)
        {
            awaitExpression.AddError($"No runtime async Await helper was found for '{operandType.Name}'");
            return new Undef(PrimType.Void);
        }

        MethodDesc method = isGeneric
            ? definition.GetSpec(ImmutableArray.Create(resultType))
            : definition;

        return compilation.Builder.CreateCall(method, operand);
    }

    private static MethodDesc? FindAwaitDefinition(TypeDefOrSpec helpers, TypeDesc awaitedType, bool isGeneric)
    {
        foreach (var method in helpers.Methods)
        {
            if (method.Name != "Await" || !method.IsStatic || method.ParamSig.Count != 1
                || method.GenericParams.Count != (isGeneric ? 1 : 0))
            {
                continue;
            }

            var parameterType = method.ParamSig[0].Type;
            if (!IsAwaitable(parameterType, out _, out var parameterIsGeneric)
                || parameterIsGeneric != isGeneric
                || parameterType.Namespace != awaitedType.Namespace
                || TypeNameSyntax.StripArity(parameterType.Name) != TypeNameSyntax.StripArity(awaitedType.Name))
            {
                continue;
            }

            return method;
        }

        return null;
    }
}
