using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using SocordiaC.Compilation.Listeners.Body;
using SocordiaC.Compilation.Scoping;
using SocordiaC.Compilation.Scoping.Items;

namespace SocordiaC.Compilation;

// The local variables of the enclosing function that a lambda reads. Each one becomes a field of the lambda's closure
// object, so the lambda sees the value the variable had when the delegate was created.
public static class LambdaCaptures
{
    // The names used in the lambda body that the enclosing scope declares as variables, in order of first use.
    public static List<VariableScopeItem> Find(AstNode body, Scope enclosing, IReadOnlyList<string>? parameters = null)
    {
        var names = new List<string>();
        CollectIdentifiers(body, names);

        var captured = new List<VariableScopeItem>();
        foreach (var name in names.Distinct())
        {
            if (parameters is not null && parameters.Contains(name))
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

    // Every name a lambda inside the given body reads, except its own parameters. A `let` with one of these names is
    // shared with the lambda, so it is stored in a box.
    public static IReadOnlySet<string> NamesReadByLambdas(AstNode body, IReadOnlySet<string>? treeCallees = null,
        bool returnsTree = false)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var lambdas = new List<LambdaExpression>();
        CollectLambdas(body, lambdas);
        foreach (var lambda in lambdas)
        {
            var found = new List<string>();
            CollectIdentifiers(lambda.Body, found);
            var parameters = lambda.Parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal);
            names.UnionWith(found.Where(name => !parameters.Contains(name)));
        }

        CollectExpressionInitializers(body, names);
        CollectTreeValues(body, treeCallees, returnsTree, names);
        return names;
    }

    private static void CollectExpressionInitializers(AstNode node, HashSet<string> names)
    {
        if (node is VariableStatement { Type: { } type } declaration
            && type.ToString()!.StartsWith("Expression<", StringComparison.Ordinal))
        {
            var found = new List<string>();
            CollectIdentifiers(declaration.Initializer, found);
            names.UnionWith(found);
        }

        foreach (var child in node.Children)
        {
            CollectExpressionInitializers(child, names);
        }
    }

    // The names in the arguments of a function that takes a tree, and in the results of one that returns a tree.
    private static void CollectTreeValues(AstNode node, IReadOnlySet<string>? treeCallees, bool returnsTree,
        HashSet<string> names)
    {
        var values = node switch
        {
            CallExpression call when treeCallees?.Contains(Utils.TreeCalleeKey(call.Callee.Name, call.Arguments.Count())) == true
                => call.Arguments,
            ReturnStatement result when returnsTree => [result.Value],
            _ => []
        };

        foreach (var value in values)
        {
            var found = new List<string>();
            CollectIdentifiers(value, found);
            names.UnionWith(found);
        }

        foreach (var child in node.Children)
        {
            CollectTreeValues(child, treeCallees, returnsTree, names);
        }
    }

    private static void CollectLambdas(AstNode node, List<LambdaExpression> lambdas)
    {
        if (node is LambdaExpression lambda)
        {
            lambdas.Add(lambda);
        }

        foreach (var child in node.Children)
        {
            CollectLambdas(child, lambdas);
        }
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
