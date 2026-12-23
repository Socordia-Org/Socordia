using System;
using System.Collections.Generic;
using System.Linq;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Binds an argument list to one callable by name or position. The caller supplies only parameter shape and argument
/// names, so the compiler can use the same rules over metadata and the language server over source symbols.
/// </summary>
public static class ArgumentBinder
{
    /// <summary>
    /// Checks whether an argument count is compatible with a callable's parameter list, taking a trailing
    /// <c>params</c> parameter into account.
    /// </summary>
    /// <param name="requiredCount">The number of parameters a call must provide.</param>
    /// <param name="declaredCount">The total number of declared parameters.</param>
    /// <param name="hasParams">Whether the callable declares a trailing <c>params</c> parameter.</param>
    /// <param name="argumentCount">The number of arguments in the call.</param>
    public static bool AcceptsArgumentCount(int requiredCount, int declaredCount, bool hasParams, int argumentCount) =>
        hasParams ? argumentCount >= requiredCount : argumentCount >= requiredCount && argumentCount <= declaredCount;

    /// <summary>
    /// Returns the source argument indices that bind as individual elements of a <c>params</c> array.
    /// </summary>
    /// <param name="binding">The binding to inspect.</param>
    public static IReadOnlyList<int> ParamsElementSources(ArgumentBinding binding)
    {
        var sources = new List<int>();
        for (var source = 0; source < binding.Kinds.Length; source++)
        {
            if (binding.Kinds[source] == ArgumentBindingKind.ParamsElement)
                sources.Add(source);
        }

        return sources;
    }

    /// <summary>
    /// Returns the source argument index when the single <c>params</c> element argument already is the parameters
    /// array, which is the normal form rather than one element of it.
    /// </summary>
    /// <param name="binding">The binding to inspect.</param>
    /// <param name="acceptsParamsArray">Decides whether an argument can be passed as the parameters array itself.</param>
    public static int SingleParamsArraySource(ArgumentBinding binding, Func<int, bool> acceptsParamsArray)
    {
        var sources = ParamsElementSources(binding);
        return sources.Count == 1 && acceptsParamsArray(sources[0]) ? sources[0] : -1;
    }

    /// <summary>
    /// Binds named and positional arguments to a parameter list known only by names, with every parameter optional.
    /// </summary>
    /// <param name="parameterNames">The names of the parameters.</param>
    /// <param name="argumentNames">The names of the arguments, or <see langword="null"/> for a positional argument.</param>
    /// <param name="binding">The binding when it succeeds.</param>
    /// <param name="failures">The reasons the binding failed, when it does.</param>
    public static bool TryBindNames(IReadOnlyList<string> parameterNames, IReadOnlyList<string?> argumentNames,
        out ArgumentBinding binding, out IReadOnlyList<ArgumentBindingFailure> failures)
    {
        var parameters = parameterNames
            .Select(name => new ArgumentParameter(name, isRequired: false))
            .ToArray();

        return TryBind(argumentNames, parameters, hasParameterNames: true, out binding, out failures);
    }

    /// <summary>
    /// Binds named and positional arguments to a parameter list, optionally accepting a result that is missing
    /// required parameters.
    /// </summary>
    /// <param name="parameters">The parameters to bind against.</param>
    /// <param name="argumentNames">The names of the arguments, or <see langword="null"/> for a positional argument.</param>
    /// <param name="allowMissingRequired">Whether missing required parameters do not count as a failure.</param>
    /// <param name="binding">The binding when it succeeds.</param>
    /// <param name="failures">The reasons the binding failed, when it does.</param>
    public static bool TryBindNames(IReadOnlyList<ArgumentParameter> parameters, IReadOnlyList<string?> argumentNames,
        bool allowMissingRequired, out ArgumentBinding binding, out IReadOnlyList<ArgumentBindingFailure> failures)
    {
        if (TryBind(argumentNames, parameters, hasParameterNames: true, out binding, out failures))
            return true;

        if (!allowMissingRequired || failures.Any(failure => failure.Kind != ArgumentBindingFailureKind.MissingRequired))
            return false;

        failures = [];
        return true;
    }

    /// <summary>
    /// Binds an argument list to one callable by position and name.
    /// </summary>
    /// <param name="argumentNames">The names of the arguments, or <see langword="null"/> for a positional argument.</param>
    /// <param name="parameters">The parameters to bind against.</param>
    /// <param name="hasParameterNames">Whether the callable's parameters can be addressed by name.</param>
    /// <param name="binding">The binding when it succeeds.</param>
    /// <param name="failures">The reasons the binding failed, when it does.</param>
    public static bool TryBind(IReadOnlyList<string?> argumentNames, IReadOnlyList<ArgumentParameter> parameters,
        bool hasParameterNames, out ArgumentBinding binding, out IReadOnlyList<ArgumentBindingFailure> failures)
    {
        var declared = parameters.Count;
        var parameterOf = new int[argumentNames.Count];
        var kinds = new ArgumentBindingKind[argumentNames.Count];
        Array.Fill(parameterOf, -1);

        var failureList = new List<ArgumentBindingFailure>();
        var hasNamed = argumentNames.Any(name => name is not null);

        if (hasNamed && !hasParameterNames)
        {
            failureList.Add(new ArgumentBindingFailure(ArgumentBindingFailureKind.ParameterNamesMissing, -1));
            binding = new ArgumentBinding(parameterOf, kinds, declared);
            failures = failureList;
            return false;
        }

        var paramsIndex = -1;
        for (var index = 0; index < declared; index++)
        {
            if (parameters[index].IsParams)
                paramsIndex = index;
        }

        var fixedCount = paramsIndex >= 0 ? declared - 1 : declared;
        var bound = new int[declared];
        Array.Fill(bound, -1);

        var positional = 0;
        var sawNamed = false;

        for (var source = 0; source < argumentNames.Count; source++)
        {
            var name = argumentNames[source];

            if (name is not null)
            {
                sawNamed = true;
                var index = -1;
                if (hasParameterNames)
                {
                    for (var candidate = 0; candidate < declared; candidate++)
                    {
                        if (parameters[candidate].Name == name)
                        {
                            index = candidate;
                            break;
                        }
                    }
                }

                if (index < 0)
                {
                    failureList.Add(new ArgumentBindingFailure(ArgumentBindingFailureKind.UnknownName, source, name));
                    continue;
                }

                if (bound[index] >= 0)
                {
                    failureList.Add(new ArgumentBindingFailure(ArgumentBindingFailureKind.DuplicateParameter, source, name));
                    continue;
                }

                bound[index] = source;
                parameterOf[source] = index;
                kinds[source] = index == paramsIndex
                    ? ArgumentBindingKind.ParamsArray
                    : ArgumentBindingKind.Parameter;
                continue;
            }

            if (sawNamed)
            {
                failureList.Add(new ArgumentBindingFailure(ArgumentBindingFailureKind.PositionalAfterNamed, source));
                continue;
            }

            if (positional < fixedCount)
            {
                var index = positional;
                positional++;
                bound[index] = source;
                parameterOf[source] = index;
                kinds[source] = ArgumentBindingKind.Parameter;
                continue;
            }

            if (paramsIndex >= 0)
            {
                if (bound[paramsIndex] < 0)
                    bound[paramsIndex] = source;

                parameterOf[source] = paramsIndex;
                kinds[source] = ArgumentBindingKind.ParamsElement;
                positional++;
                continue;
            }

            failureList.Add(new ArgumentBindingFailure(ArgumentBindingFailureKind.TooManyArguments, source));
        }

        for (var index = 0; index < fixedCount; index++)
        {
            if (bound[index] < 0 && parameters[index].IsRequired)
            {
                failureList.Add(new ArgumentBindingFailure(ArgumentBindingFailureKind.MissingRequired, -1,
                    hasParameterNames ? parameters[index].Name : null));
            }
        }

        binding = new ArgumentBinding(parameterOf, kinds, declared);
        failures = failureList;
        return failureList.Count == 0;
    }
}
