using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR;
using Socordia.Semantics.Binding;
using SocordiaC.Compilation.Listeners.Body;
using System.Collections.Immutable;

namespace SocordiaC.Compilation;

public partial class Utils
{
    public static Value ConvertToParameter(Value argument, TypeDesc parameterType, BodyCompilation compilation) =>
        ConvertParameter(argument, parameterType, compilation);

    public static TypeDesc? NamedArgumentParameterType(MethodDesc method, ArgumentBinding binding, int source,
        int receiverCount, bool unwrapByref = true) =>
        ArgumentTypeRules.GetArgumentTargetType(method, binding, source, receiverCount, unwrapByref);

    public static bool AcceptsNamedArguments(MethodDesc method, ArgumentBinding binding,
        IReadOnlyList<Value> sourceValues, int receiverCount, Value? extensionReceiver = null) =>
        AcceptsBoundArguments(method, binding, sourceValues, receiverCount, extensionReceiver);

    public static bool AcceptsBoundArguments(MethodDesc method, ArgumentBinding binding,
        IReadOnlyList<Value> sourceValues, int receiverCount, Value? extensionReceiver = null) =>
        ArgumentTypeRules.Accepts(method, binding,
            [.. sourceValues.Select(value => value.ResultType)], receiverCount, extensionReceiver?.ResultType);

    public static Value[] ConvertNamedArguments(MethodDesc method, ArgumentBinding binding,
        IReadOnlyList<Value> sourceValues, BodyCompilation compilation, int receiverCount,
        Func<int, Value?>? omittedValue = null)
    {
        var declared = Math.Max(0, method.ParamSig.Count - receiverCount);
        var slots = new Value?[declared];
        var paramsIndex = ParamsParameter(method) is null ? -1 : declared - 1;
        var paramsType = paramsIndex >= 0 ? method.ParamSig[receiverCount + paramsIndex].Type : null;

        var normalFormSource = paramsIndex >= 0 && paramsType is not null && TryParamsElementType(paramsType, out _)
            ? ArgumentBinder.SingleParamsArraySource(binding, source =>
                ImplicitTypeCastTable.CanAssignTo(sourceValues[source].ResultType, paramsType))
            : -1;

        var paramsElements = new List<Value>();
        for (var source = 0; source < sourceValues.Count; source++)
        {
            var index = binding.ParameterOf[source];
            if (index < 0 || index >= declared)
            {
                continue;
            }

            if (binding.Kinds[source] == ArgumentBindingKind.ParamsArray || source == normalFormSource)
            {
                slots[index] = sourceValues[source];
            }
            else if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement)
            {
                paramsElements.Add(sourceValues[source]);
            }
            else
            {
                slots[index] = sourceValues[source];
            }
        }

        if (paramsIndex >= 0 && slots[paramsIndex] is null && paramsType is not null
            && TryParamsElementType(paramsType, out var elementType))
        {
            if (paramsElements.Count == 0)
            {
                slots[paramsIndex] = compilation.Builder.CreateNewArray(elementType, ConstInt.CreateI(0));
            }
            else
            {
                var packed = compilation.Builder.CreateNewArray(elementType, ConstInt.CreateI(paramsElements.Count));
                for (var index = 0; index < paramsElements.Count; index++)
                {
                    compilation.Builder.CreateArrayStore(packed, ConstInt.CreateI(index),
                        ConvertTo(paramsElements[index], elementType, compilation), elementType, false);
                }

                slots[paramsIndex] = packed;
            }
        }

        var converted = new List<Value>(declared);
        for (var index = 0; index < declared; index++)
        {
            var parameterType = method.ParamSig[index + receiverCount].Type;
            Value argument;

            if (slots[index] is { } supplied)
            {
                argument = supplied;
            }
            else if (omittedValue?.Invoke(index) is { } callerValue)
            {
                argument = callerValue;
            }
            else if (TryGetDefaultValue(method, index + receiverCount, out var fallback))
            {
                argument = fallback is null && parameterType is TypeDefOrSpec { IsValueType: true }
                    ? compilation.Builder.CreateDefaultOf(parameterType)
                    : ConvertTo(CreateLiteral(fallback), parameterType, compilation);
            }
            else
            {
                argument = compilation.Builder.CreateDefaultOf(parameterType);
            }

            converted.Add(ConvertParameter(argument, parameterType, compilation));
        }

        return [.. converted];
    }

    public static bool TryParamsElementType(TypeDesc type, out TypeDesc element) =>
        ArgumentTypeRules.TryGetParamsElementType(type, out element);
}
