using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.Semantics.Binding;

namespace SocordiaC.Compilation;

// Binds the arguments of a call to the parameters of one callable by name. Candidate search is side-effect free: errors
// are collected and reported only once the chosen overload (or the best failure) is known.
public static class NamedArgumentBinder
{
    public static bool TryBind(MethodDesc method, IReadOnlyList<AstNode> arguments, int receiverCount,
        out ArgumentBinding binding, out IReadOnlyList<ArgumentBindingFailure> failures)
    {
        var declared = DeclaredCount(method, receiverCount);
        var names = ParameterNames(method, receiverCount, declared);
        var parameters = CreateParameters(method, names, receiverCount, declared);
        var argumentNames = arguments
            .Select(argument => argument is NamedArgument named ? named.Name : null)
            .ToList();

        return ArgumentBinder.TryBind(argumentNames, parameters, names is not null, out binding, out failures);
    }

    public static bool TryBindPositional(MethodDesc method, int argumentCount, int receiverCount,
        out ArgumentBinding binding)
    {
        var declared = DeclaredCount(method, receiverCount);
        var names = ParameterNames(method, receiverCount, declared);
        var parameters = CreateParameters(method, names, receiverCount, declared);

        return ArgumentBinder.TryBind(new string?[argumentCount], parameters, hasParameterNames: false,
            out binding, out _);
    }

    public static void ReportFailures(AstNode node, IReadOnlyList<AstNode> arguments,
        IReadOnlyList<ArgumentBindingFailure> failures)
    {
        var reported = new HashSet<string>(StringComparer.Ordinal);

        foreach (var failure in failures)
        {
            string message;
            AstNode target;

            switch (failure.Kind)
            {
                case ArgumentBindingFailureKind.UnknownName:
                    message = $"No parameter named '{failure.ParameterName}'";
                    target = ArgumentAt(node, arguments, failure.ArgumentIndex);
                    break;
                case ArgumentBindingFailureKind.DuplicateParameter:
                    message = $"Parameter '{failure.ParameterName}' is already given";
                    target = ArgumentAt(node, arguments, failure.ArgumentIndex);
                    break;
                case ArgumentBindingFailureKind.PositionalAfterNamed:
                    message = "A positional argument cannot follow a named argument";
                    target = ArgumentAt(node, arguments, failure.ArgumentIndex);
                    break;
                case ArgumentBindingFailureKind.TooManyArguments:
                    message = "Too many arguments for this function";
                    target = ArgumentAt(node, arguments, failure.ArgumentIndex);
                    break;
                case ArgumentBindingFailureKind.MissingRequired:
                    message = $"Missing required argument '{failure.ParameterName}'";
                    target = node;
                    break;
                case ArgumentBindingFailureKind.ParameterNamesMissing:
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

    private static int DeclaredCount(MethodDesc method, int receiverCount) =>
        Math.Max(0, method.ParamSig.Count - receiverCount);

    private static ArgumentParameter[] CreateParameters(MethodDesc method, string?[]? names, int receiverCount,
        int declared)
    {
        var paramsIndex = Utils.ParamsParameter(method) is null ? -1 : declared - 1;
        var parameters = new ArgumentParameter[declared];

        for (var index = 0; index < declared; index++)
        {
            parameters[index] = new ArgumentParameter(
                names?[index],
                Utils.IsRequiredParameter(method, index, receiverCount),
                index == paramsIndex);
        }

        return parameters;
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
