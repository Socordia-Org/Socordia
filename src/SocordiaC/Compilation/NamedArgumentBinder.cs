using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;

namespace SocordiaC.Compilation;

// Binds the arguments of a call to the parameters of one method by name. A positional argument fills the next parameter,
// a named argument fills the parameter of its name, and a parameter the call leaves out stays empty for its default.
// The result is the argument nodes in parameter order, with null where an optional parameter is left out.
public static class NamedArgumentBinder
{
    // `parameterOf` gives, for each argument in source order, the index of the parameter it binds to.
    public static bool TryBind(MethodDef method, IReadOnlyList<AstNode> arguments, int receiverCount,
        out AstNode?[] bound, out int[] parameterOf)
    {
        var parameters = method.Params.Skip(receiverCount).ToList();
        bound = new AstNode?[parameters.Count];
        parameterOf = new int[arguments.Count];
        var positionalCount = 0;
        var sawNamed = false;
        var valid = true;

        for (var source = 0; source < arguments.Count; source++)
        {
            var argument = arguments[source];
            if (argument is NamedArgument named)
            {
                sawNamed = true;
                var index = parameters.FindIndex(parameter => parameter.Name == named.Name);
                if (index < 0)
                {
                    argument.AddError($"No parameter named '{named.Name}'");
                    valid = false;
                }
                else if (bound[index] is not null)
                {
                    argument.AddError($"Parameter '{named.Name}' is already given");
                    valid = false;
                }
                else
                {
                    bound[index] = named.Value;
                    parameterOf[source] = index;
                }

                continue;
            }

            // A positional argument after a named one has no unambiguous position, so it is an error.
            if (sawNamed)
            {
                argument.AddError("A positional argument cannot follow a named argument");
                valid = false;
                continue;
            }

            if (positionalCount >= parameters.Count)
            {
                argument.AddError("Too many arguments for this function");
                valid = false;
                continue;
            }

            bound[positionalCount] = argument;
            parameterOf[source] = positionalCount;
            positionalCount++;
        }

        return valid;
    }
}
