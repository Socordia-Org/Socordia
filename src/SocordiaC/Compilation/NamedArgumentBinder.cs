using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.Semantics.Binding;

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
        var names = ParameterNames(method, receiverCount, declared);
        var paramsIndex = Utils.ParamsParameter(method) is null ? -1 : declared - 1;

        var parameters = new ArgumentParameter[declared];
        for (var index = 0; index < declared; index++)
        {
            parameters[index] = new ArgumentParameter(
                names?[index],
                Utils.IsRequiredParameter(method, index, receiverCount),
                index == paramsIndex);
        }

        var argumentNames = arguments
            .Select(argument => argument is NamedArgument named ? named.Name : null)
            .ToList();

        var success = ArgumentBinder.TryBind(argumentNames, parameters, names is not null,
            out var sharedBinding, out var sharedFailures);

        binding = new NamedArgumentBinding(method, receiverCount, sharedBinding.ParameterOf,
            sharedBinding.Kinds.Select(MapKind).ToArray(), sharedBinding.ParameterCount);
        failures = sharedFailures
            .Select(failure => new NamedArgumentFailure(MapFailureKind(failure.Kind), failure.ArgumentIndex,
                failure.ParameterName))
            .ToList();
        return success;
    }

    private static BoundArgumentKind MapKind(ArgumentBindingKind kind) => kind switch
    {
        ArgumentBindingKind.Parameter => BoundArgumentKind.Parameter,
        ArgumentBindingKind.ParamsElement => BoundArgumentKind.ParamsElement,
        ArgumentBindingKind.ParamsArray => BoundArgumentKind.ParamsArray,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    private static NamedArgumentFailureKind MapFailureKind(ArgumentBindingFailureKind kind) => kind switch
    {
        ArgumentBindingFailureKind.UnknownName => NamedArgumentFailureKind.UnknownName,
        ArgumentBindingFailureKind.DuplicateParameter => NamedArgumentFailureKind.DuplicateParameter,
        ArgumentBindingFailureKind.PositionalAfterNamed => NamedArgumentFailureKind.PositionalAfterNamed,
        ArgumentBindingFailureKind.TooManyArguments => NamedArgumentFailureKind.TooManyArguments,
        ArgumentBindingFailureKind.MissingRequired => NamedArgumentFailureKind.MissingRequired,
        ArgumentBindingFailureKind.ParameterNamesMissing => NamedArgumentFailureKind.MethodHasNoParameterNames,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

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
