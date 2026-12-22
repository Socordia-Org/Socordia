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
        int receiverCount)
    {
        var index = binding.ParameterOf[source];
        if (index < 0)
        {
            return null;
        }

        var parameter = index + receiverCount;
        if (parameter >= method.ParamSig.Count)
        {
            return null;
        }

        var type = method.ParamSig[parameter].Type;
        if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement && TryParamsElementType(type, out var element))
        {
            return element;
        }

        return type is ByrefType byref ? byref.ElemType : type;
    }

    public static bool AcceptsNamedArguments(MethodDesc method, ArgumentBinding binding,
        IReadOnlyList<Value> sourceValues, int receiverCount, Value? extensionReceiver = null)
    {
        if (binding.Kinds.Length != sourceValues.Count)
        {
            return false;
        }

        if (extensionReceiver is not null)
        {
            if (method.ParamSig.Count == 0)
            {
                return false;
            }

            var receiverTarget = method.ParamSig[0].Type is ByrefType receiverByref
                ? receiverByref.ElemType
                : method.ParamSig[0].Type;

            if (!ImplicitTypeCastTable.CanAssignTo(extensionReceiver.ResultType, receiverTarget))
            {
                return false;
            }
        }

        var paramsIndex = ParamsParameter(method) is null ? -1 : method.ParamSig.Count - receiverCount - 1;
        var paramsParameterType = paramsIndex >= 0 ? method.ParamSig[receiverCount + paramsIndex].Type : null;
        var elementSources = new List<int>();

        for (var source = 0; source < sourceValues.Count; source++)
        {
            var index = binding.ParameterOf[source];
            if (index < 0 || index + receiverCount >= method.ParamSig.Count)
            {
                return false;
            }

            var parameterType = method.ParamSig[index + receiverCount].Type;
            var target = parameterType;

            if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement)
            {
                if (parameterType is not (ArrayType or MDArrayType))
                {
                    return false;
                }

                elementSources.Add(source);
                continue;
            }

            if (target is ByrefType byref)
            {
                target = byref.ElemType;
            }

            if (!ImplicitTypeCastTable.CanAssignTo(sourceValues[source].ResultType, target))
            {
                return false;
            }
        }

        if (elementSources.Count > 0 && paramsParameterType is not null)
        {
            // A single extra argument that already is the array is the normal form, not one element of the array.
            if (elementSources.Count == 1
                && ImplicitTypeCastTable.CanAssignTo(sourceValues[elementSources[0]].ResultType, paramsParameterType))
            {
                return true;
            }

            if (!TryParamsElementType(paramsParameterType, out var elementType))
            {
                return false;
            }

            return elementSources.All(source =>
                ImplicitTypeCastTable.CanAssignTo(sourceValues[source].ResultType, elementType));
        }

        return true;
    }

    public static Value[] ConvertNamedArguments(MethodDesc method, ArgumentBinding binding,
        IReadOnlyList<Value> sourceValues, BodyCompilation compilation, int receiverCount,
        Func<int, Value?>? omittedValue = null)
    {
        var declared = Math.Max(0, method.ParamSig.Count - receiverCount);
        var slots = new Value?[declared];
        var paramsIndex = ParamsParameter(method) is null ? -1 : declared - 1;
        var paramsType = paramsIndex >= 0 ? method.ParamSig[receiverCount + paramsIndex].Type : null;

        var elementSources = new List<int>();
        for (var source = 0; source < sourceValues.Count; source++)
        {
            if (binding.ParameterOf[source] < 0)
            {
                continue;
            }

            if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement)
            {
                elementSources.Add(source);
            }
        }

        var normalFormSource = -1;
        if (paramsIndex >= 0 && paramsType is ArrayType or MDArrayType && elementSources.Count == 1
            && ImplicitTypeCastTable.CanAssignTo(sourceValues[elementSources[0]].ResultType, paramsType))
        {
            normalFormSource = elementSources[0];
        }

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

    private static bool TryParamsElementType(TypeDesc type, out TypeDesc element)
    {
        switch (type)
        {
            case ArrayType array:
                element = array.ElemType;
                return true;
            case MDArrayType array:
                element = array.ElemType;
                return true;
            default:
                element = type;
                return false;
        }
    }
}
