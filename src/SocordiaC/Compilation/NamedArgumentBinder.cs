using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;

namespace SocordiaC.Compilation;

public enum BoundArgumentKind
{
    Parameter,
    ParamsElement,
    ParamsArray
}

public enum NamedArgumentFailureKind
{
    UnknownName,
    DuplicateParameter,
    PositionalAfterNamed,
    TooManyArguments,
    MissingRequired,
    MethodHasNoParameterNames
}

public sealed record NamedArgumentFailure(NamedArgumentFailureKind Kind, int ArgumentIndex, string? ParameterName = null);

// For each argument in source order: the parameter it binds to and whether it is a regular parameter, one element packed
// into the params array, or the whole params array itself.
public sealed class NamedArgumentBinding
{
    public NamedArgumentBinding(MethodDesc method, int receiverCount, int[] parameterOf, BoundArgumentKind[] kinds,
        int parameterCount)
    {
        Method = method;
        ReceiverCount = receiverCount;
        ParameterOf = parameterOf;
        Kinds = kinds;
        ParameterCount = parameterCount;
    }

    public MethodDesc Method { get; }
    public int ReceiverCount { get; }
    public int[] ParameterOf { get; }
    public BoundArgumentKind[] Kinds { get; }
    public int ParameterCount { get; }
}

// Binds the arguments of a call to the parameters of one callable by name. Candidate search is side-effect free: errors
// are collected and reported only once the chosen overload (or the best failure) is known.
public static class NamedArgumentBinder
{
    public static bool TryBind(MethodDesc method, IReadOnlyList<AstNode> arguments, int receiverCount,
        out NamedArgumentBinding binding, out IReadOnlyList<NamedArgumentFailure> failures)
    {
        var declared = Math.Max(0, method.ParamSig.Count - receiverCount);
        var parameterOf = new int[arguments.Count];
        var kinds = new BoundArgumentKind[arguments.Count];
        Array.Fill(parameterOf, -1);

        var failureList = new List<NamedArgumentFailure>();
        var hasNamed = arguments.Any(argument => argument is NamedArgument);
        var names = ParameterNames(method, receiverCount, declared);

        if (hasNamed && names is null)
        {
            failureList.Add(new NamedArgumentFailure(NamedArgumentFailureKind.MethodHasNoParameterNames, -1));
            binding = new NamedArgumentBinding(method, receiverCount, parameterOf, kinds, declared);
            failures = failureList;
            return false;
        }

        var paramsIndex = Utils.ParamsParameter(method) is null ? -1 : declared - 1;
        var fixedCount = paramsIndex >= 0 ? declared - 1 : declared;
        var bound = new int[declared];
        Array.Fill(bound, -1);

        var positional = 0;
        var sawNamed = false;

        for (var source = 0; source < arguments.Count; source++)
        {
            var argument = arguments[source];

            if (argument is NamedArgument named)
            {
                sawNamed = true;
                var index = -1;
                if (names is not null)
                {
                    for (var candidate = 0; candidate < names.Length; candidate++)
                    {
                        if (names[candidate] == named.Name)
                        {
                            index = candidate;
                            break;
                        }
                    }
                }

                if (index < 0)
                {
                    failureList.Add(new NamedArgumentFailure(NamedArgumentFailureKind.UnknownName, source, named.Name));
                    continue;
                }

                if (bound[index] >= 0)
                {
                    failureList.Add(new NamedArgumentFailure(NamedArgumentFailureKind.DuplicateParameter, source,
                        named.Name));
                    continue;
                }

                bound[index] = source;
                parameterOf[source] = index;
                kinds[source] = index == paramsIndex ? BoundArgumentKind.ParamsArray : BoundArgumentKind.Parameter;
                continue;
            }

            if (sawNamed)
            {
                failureList.Add(new NamedArgumentFailure(NamedArgumentFailureKind.PositionalAfterNamed, source));
                continue;
            }

            if (positional < fixedCount)
            {
                var index = positional;
                positional++;
                bound[index] = source;
                parameterOf[source] = index;
                kinds[source] = BoundArgumentKind.Parameter;
                continue;
            }

            if (paramsIndex >= 0)
            {
                if (bound[paramsIndex] < 0)
                {
                    bound[paramsIndex] = source;
                }

                parameterOf[source] = paramsIndex;
                kinds[source] = BoundArgumentKind.ParamsElement;
                positional++;
                continue;
            }

            failureList.Add(new NamedArgumentFailure(NamedArgumentFailureKind.TooManyArguments, source));
        }

        for (var index = 0; index < fixedCount; index++)
        {
            if (bound[index] < 0 && Utils.IsRequiredParameter(method, index, receiverCount))
            {
                failureList.Add(new NamedArgumentFailure(NamedArgumentFailureKind.MissingRequired, -1,
                    names?[index]));
            }
        }

        binding = new NamedArgumentBinding(method, receiverCount, parameterOf, kinds, declared);
        failures = failureList;
        return failureList.Count == 0;
    }

    public static void ReportFailures(AstNode node, IReadOnlyList<AstNode> arguments,
        IReadOnlyList<NamedArgumentFailure> failures)
    {
        var reported = new HashSet<string>(StringComparer.Ordinal);

        foreach (var failure in failures)
        {
            string message;
            AstNode target;

            switch (failure.Kind)
            {
                case NamedArgumentFailureKind.UnknownName:
                    message = $"No parameter named '{failure.ParameterName}'";
                    target = ArgumentAt(node, arguments, failure.ArgumentIndex);
                    break;
                case NamedArgumentFailureKind.DuplicateParameter:
                    message = $"Parameter '{failure.ParameterName}' is already given";
                    target = ArgumentAt(node, arguments, failure.ArgumentIndex);
                    break;
                case NamedArgumentFailureKind.PositionalAfterNamed:
                    message = "A positional argument cannot follow a named argument";
                    target = ArgumentAt(node, arguments, failure.ArgumentIndex);
                    break;
                case NamedArgumentFailureKind.TooManyArguments:
                    message = "Too many arguments for this function";
                    target = ArgumentAt(node, arguments, failure.ArgumentIndex);
                    break;
                case NamedArgumentFailureKind.MissingRequired:
                    message = $"Missing required argument '{failure.ParameterName}'";
                    target = node;
                    break;
                case NamedArgumentFailureKind.MethodHasNoParameterNames:
                    message = "The function does not provide parameter names";
                    target = node;
                    break;
                default:
                    continue;
            }

            if (reported.Add(message))
            {
                target.AddError(message);
            }
        }
    }

    private static AstNode ArgumentAt(AstNode node, IReadOnlyList<AstNode> arguments, int index) =>
        index >= 0 && index < arguments.Count ? arguments[index] : node;

    private static string?[]? ParameterNames(MethodDesc method, int receiverCount, int declared)
    {
        MethodDef? definition = method switch
        {
            MethodDef direct => direct,
            MethodSpec spec => spec.Definition,
            _ => null
        };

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
}
