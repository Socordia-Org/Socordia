using Cilica.AsmIO;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Maps bound arguments to the parameter types they target and checks their source types against that binding. This
/// covers normal parameters, <c>params</c> elements, the <c>params</c> array itself and by-reference parameters, so
/// compiler metadata and the language server apply the same argument-type rules after named binding.
/// </summary>
public static class ArgumentTypeRules
{
    /// <summary>
    /// Reads the element type of a <c>params</c> array type.
    /// </summary>
    /// <param name="type">The parameter type to inspect.</param>
    /// <param name="element">The array element type when <paramref name="type"/> is an array.</param>
    /// <returns><see langword="true"/> when <paramref name="type"/> is a single- or multi-dimensional array.</returns>
    public static bool TryGetParamsElementType(TypeDesc type, out TypeDesc element)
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

    /// <summary>
    /// Returns the declared parameter type a bound source argument targets, or <see langword="null"/> when the binding
    /// does not reference a declared parameter.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="binding">The named or positional binding of the source arguments.</param>
    /// <param name="source">The source argument index in the call.</param>
    /// <param name="receiverCount">The number of leading parameters that belong to the receiver.</param>
    /// <param name="unwrapByref">
    /// Whether a by-reference parameter resolves to the element type instead of the managed pointer.
    /// </param>
    public static TypeDesc? GetArgumentTargetType(MethodDesc method, ArgumentBinding binding, int source,
        int receiverCount, bool unwrapByref = true)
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
        if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement
            && TryGetParamsElementType(type, out var element))
        {
            return element;
        }

        return unwrapByref && type is ByrefType byref ? byref.ElemType : type;
    }

    /// <summary>
    /// Whether every source argument type can be assigned to the parameter its binding targets. Passing a single array
    /// as the <c>params</c> array itself is accepted as the normal form, while multiple <c>params</c> elements are
    /// checked against the element type.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="binding">The binding of the source arguments.</param>
    /// <param name="sourceTypes">The source argument types in call order.</param>
    /// <param name="receiverCount">The number of leading parameters that belong to the receiver.</param>
    /// <param name="extensionReceiver">The receiver type of an extension method, when one is supplied.</param>
    public static bool Accepts(MethodDesc method, ArgumentBinding binding, IReadOnlyList<TypeDesc> sourceTypes,
        int receiverCount, TypeDesc? extensionReceiver = null)
    {
        if (binding.Kinds.Length != sourceTypes.Count)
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

            if (!ConversionRules.CanAssignTo(extensionReceiver, receiverTarget))
            {
                return false;
            }
        }

        var paramsIndex = ParameterRules.ParamsParameter(method) is null ? -1 : method.ParamSig.Count - receiverCount - 1;
        var paramsParameterType = paramsIndex >= 0 ? method.ParamSig[receiverCount + paramsIndex].Type : null;

        for (var source = 0; source < sourceTypes.Count; source++)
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
                if (!TryGetParamsElementType(parameterType, out _))
                {
                    return false;
                }

                continue;
            }

            if (target is ByrefType byref)
            {
                target = byref.ElemType;
            }

            if (!ConversionRules.CanAssignTo(sourceTypes[source], target))
            {
                return false;
            }
        }

        var elementSources = ArgumentBinder.ParamsElementSources(binding);
        if (elementSources.Count > 0 && paramsParameterType is not null)
        {
            if (ArgumentBinder.SingleParamsArraySource(binding, source =>
                    ConversionRules.CanAssignTo(sourceTypes[source], paramsParameterType)) >= 0)
            {
                return true;
            }

            if (!TryGetParamsElementType(paramsParameterType, out var elementType))
            {
                return false;
            }

            return elementSources.All(source => ConversionRules.CanAssignTo(sourceTypes[source], elementType));
        }

        return true;
    }

    /// <summary>
    /// Whether the source argument types exactly match the declared target types of the binding, without implicit
    /// conversions. This is used to prefer an exact overload before falling back to assignable candidates.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="binding">The binding of the source arguments.</param>
    /// <param name="sourceTypes">The source argument types in call order.</param>
    /// <param name="receiverCount">The number of leading parameters that belong to the receiver.</param>
    /// <param name="extensionReceiver">The receiver type of an extension method, when one is supplied.</param>
    public static bool IsExact(MethodDesc method, ArgumentBinding binding, IReadOnlyList<TypeDesc> sourceTypes,
        int receiverCount, TypeDesc? extensionReceiver = null)
    {
        if (extensionReceiver is not null)
        {
            if (method.ParamSig.Count == 0 || method.ParamSig[0].Type != extensionReceiver)
            {
                return false;
            }
        }

        for (var source = 0; source < sourceTypes.Count; source++)
        {
            var type = GetArgumentTargetType(method, binding, source, receiverCount, unwrapByref: false);
            if (type is null || type != sourceTypes[source])
            {
                return false;
            }
        }

        return true;
    }
}
