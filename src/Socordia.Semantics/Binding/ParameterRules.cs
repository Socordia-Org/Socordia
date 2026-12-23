using System.Reflection;
using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Reads the parameter shape of a Cilica method: required and optional parameters, <c>params</c> arrays, names and
/// default values. The compiler and the shared argument binder use these rules so callable signatures are interpreted
/// the same way over metadata and runtime methods.
/// </summary>
public static class ParameterRules
{
    /// <summary>
    /// The number of parameters a call supplies, excluding an implicit receiver.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="receiverCount">The number of leading parameters that belong to the receiver.</param>
    public static int DeclaredCount(MethodDesc method, int receiverCount) =>
        Math.Max(0, method.ParamSig.Count - receiverCount);

    /// <summary>
    /// The trailing parameter marked with the runtime's <c>ParamArrayAttribute</c>, or <see langword="null"/> when the
    /// method has no <c>params</c> parameter.
    /// </summary>
    /// <param name="method">The method description.</param>
    public static ParamDef? ParamsParameter(MethodDesc method)
    {
        MethodDef? definition = DefinitionOf(method);

        if (definition is not { Params.IsDefaultOrEmpty: false })
        {
            return null;
        }

        var last = definition.Params[^1];

        return last.GetCustomAttribs(false).Any(attrib => attrib.Type.Name == "ParamArrayAttribute") ? last : null;
    }

    /// <summary>
    /// The parameters a call must provide: everything without a default value. A <c>params</c> parameter counts as
    /// optional because an empty array stands in for it.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="receiverCount">The number of leading parameters that belong to the receiver.</param>
    public static int RequiredCount(MethodDesc method, int receiverCount)
    {
        var required = DeclaredCount(method, receiverCount);

        while (required > 0 && !IsRequiredParameter(method, required - 1, receiverCount))
        {
            required--;
        }

        return required;
    }

    /// <summary>
    /// Whether the parameter at the given argument index has to be passed. The index is counted from the first
    /// parameter after the receiver.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="index">The argument index after the receiver.</param>
    /// <param name="receiverCount">The number of leading parameters that belong to the receiver.</param>
    public static bool IsRequiredParameter(MethodDesc method, int index, int receiverCount)
    {
        if (ParamsParameter(method) is not null && index == DeclaredCount(method, receiverCount) - 1)
        {
            return false;
        }

        return !TryGetDefaultValue(method, index + receiverCount, out _);
    }

    /// <summary>
    /// Whether a call may pass that many arguments: a <c>params</c> method takes its fixed parameters and any number
    /// after, and a parameter with a default value may be left out.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="count">The number of arguments in the call.</param>
    /// <param name="receiverCount">The number of leading parameters that belong to the receiver.</param>
    public static bool AcceptsArgumentCount(MethodDesc method, int count, int receiverCount) =>
        ArgumentBinder.AcceptsArgumentCount(RequiredCount(method, receiverCount), DeclaredCount(method, receiverCount),
            ParamsParameter(method) is not null, count);

    /// <summary>
    /// The literal a parameter falls back to when a call leaves it out. The default is read from the parameter's flags
    /// so an optional <c>string? message = null</c> is distinguishable from a required parameter without a default.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="parameterIndex">The index including any receiver parameters.</param>
    /// <param name="value">The default value when the parameter has one.</param>
    public static bool TryGetDefaultValue(MethodDesc method, int parameterIndex, out object? value)
    {
        value = null;

        var definition = DefinitionOf(method);

        // A method without a parameter table of its own (an interface member of a referenced type) has its defaults only
        // in the runtime, so they are read there.
        if (definition is null || definition.Params.IsDefaultOrEmpty)
        {
            return TryGetRuntimeDefaultValue(method, parameterIndex, out value);
        }

        if (parameterIndex >= definition.Params.Length)
        {
            return false;
        }

        var parameter = definition.Params[parameterIndex];
        if (!parameter.Attribs.HasFlag(ParameterAttributes.Optional)
            && !parameter.Attribs.HasFlag(ParameterAttributes.HasDefault))
        {
            return false;
        }

        value = parameter.DefaultValue;
        return true;
    }

    /// <summary>
    /// The declared parameter names of a method, excluding receiver parameters, or <see langword="null"/> when the
    /// method has no metadata parameter table for them.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="receiverCount">The number of leading parameters that belong to the receiver.</param>
    public static string?[]? ParameterNames(MethodDesc method, int receiverCount)
    {
        var declared = DeclaredCount(method, receiverCount);
        var definition = DefinitionOf(method);

        if (definition is not { Params.IsDefaultOrEmpty: false }
            || definition.Params.Length < declared + receiverCount)
        {
            return null;
        }

        var names = new string?[declared];
        for (var index = 0; index < declared; index++)
        {
            names[index] = definition.Params[index + receiverCount].Name;
        }

        return names;
    }

    /// <summary>
    /// Creates the shared argument shapes of a method and returns its parameter names for named binding.
    /// </summary>
    /// <param name="method">The method description.</param>
    /// <param name="receiverCount">The number of leading parameters that belong to the receiver.</param>
    /// <param name="names">The declared parameter names, or <see langword="null"/> when metadata provides none.</param>
    public static ArgumentParameter[] CreateArgumentParameters(MethodDesc method, int receiverCount,
        out string?[]? names)
    {
        var declared = DeclaredCount(method, receiverCount);
        names = ParameterNames(method, receiverCount);
        var paramsIndex = ParamsParameter(method) is null ? -1 : declared - 1;
        var parameters = new ArgumentParameter[declared];

        for (var index = 0; index < declared; index++)
        {
            parameters[index] = new ArgumentParameter(
                names?[index],
                IsRequiredParameter(method, index, receiverCount),
                index == paramsIndex);
        }

        return parameters;
    }

    private static MethodDef? DefinitionOf(MethodDesc method) => method switch
    {
        MethodDef direct => direct,
        MethodSpec spec => spec.Definition,
        _ => null
    };

    // A referenced runtime method has no parameter table in this compilation, so its defaults are read from the
    // runtime's own method. The method is found by the full name of its declaring type, its name, and its parameter
    // count, which is unique for the methods that have optional parameters.
    private static bool TryGetRuntimeDefaultValue(MethodDesc method, int parameterIndex, out object? value)
    {
        value = null;

        if (method.DeclaringType is not { } declaring || method.ParamSig.Count <= parameterIndex)
        {
            return false;
        }

        var fullName = NameText.Qualify(declaring.Namespace, declaring.Name);
        var runtimeType = AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(fullName, throwOnError: false))
            .FirstOrDefault(type => type is not null);

        if (runtimeType is null)
        {
            return false;
        }

        var runtimeMethod = runtimeType.GetMethods()
            .Where(candidate => candidate.Name == method.Name && candidate.GetParameters().Length == method.ParamSig.Count)
            .ToList();

        if (runtimeMethod.Count != 1)
        {
            return false;
        }

        var parameter = runtimeMethod[0].GetParameters()[parameterIndex];
        if (!parameter.HasDefaultValue)
        {
            return false;
        }

        value = parameter.DefaultValue;
        return true;
    }
}
