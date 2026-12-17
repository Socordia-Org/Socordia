using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation;

// The local variables of the enclosing function that a lambda reads. Each one becomes a field of the lambda's closure
// object, so the lambda sees the value the variable had when the delegate was created.
public static class LambdaCaptures
{
    // The names used in the lambda body that the enclosing scope declares as variables, in order of first use.
    public static List<VariableScopeItem> Find(LambdaExpression lambda, Scope enclosing)
    {
        var names = new List<string>();
        CollectIdentifiers(lambda.Body, names);

        var captured = new List<VariableScopeItem>();
        foreach (var name in names.Distinct())
        {
            if (lambda.Parameters.Any(parameter => parameter.Name == name))
            {
                continue;
            }

            if (enclosing.TryGet<ScopeItem>(name, out var item) && item is VariableScopeItem variable)
            {
                captured.Add(variable);
            }
        }

        return captured;
    }

    private static void CollectIdentifiers(AstNode node, List<string> names)
    {
        if (node is Identifier identifier)
        {
            names.Add(identifier.Name);
        }

        foreach (var child in node.Children)
        {
            CollectIdentifiers(child, names);
        }
    }
}
