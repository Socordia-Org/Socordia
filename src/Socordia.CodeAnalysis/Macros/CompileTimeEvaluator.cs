using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.CodeAnalysis.Macros;

// Runs the compile-time part of a typed macro body. An `if` whose condition compares `#typeof(param)` with a string
// is resolved here, from the argument types, and the chosen branch's quotation gives the expansion source.
public static class CompileTimeEvaluator
{
    // Returns the quoted source the body expands to, or null when no quotation is reached for these argument types.
    public static string? Expand(Block body, IReadOnlyDictionary<string, string> argumentTypes)
    {
        foreach (var statement in body.Children.OfType<AstNode>())
        {
            var result = Evaluate(statement, argumentTypes);
            if (result is not null)
            {
                return result;
            }
        }

        return null;
    }

    private static string? Evaluate(AstNode node, IReadOnlyDictionary<string, string> argumentTypes)
    {
        switch (node)
        {
            case QuasiQuote quote:
                return quote.Source;

            case ReturnStatement ret when ret.Value is QuasiQuote returned:
                return returned.Source;

            case IfStatement branch:
                var taken = Choose(branch, argumentTypes);
                return taken is null ? null : Expand(taken, argumentTypes);

            default:
                return null;
        }
    }

    // Picks the branch whose condition holds. Only the `#typeof(param) == "Type"` form is known at compile time.
    private static Block? Choose(IfStatement branch, IReadOnlyDictionary<string, string> argumentTypes)
    {
        return TypeMatches(branch.Condition, argumentTypes) ? branch.Body : branch.ElseBlock;
    }

    private static bool TypeMatches(AstNode condition, IReadOnlyDictionary<string, string> argumentTypes)
    {
        if (condition is not BinaryOperatorExpression { Operator: "==" } equals)
        {
            return false;
        }

        if (equals.Left is not MacroCallExpression { Callee.Name: "typeof" } typeOf
            || typeOf.ArgumentSources.Count != 1)
        {
            return false;
        }

        var parameter = typeOf.ArgumentSources[0].Trim();
        return argumentTypes.TryGetValue(parameter, out var actual)
            && equals.Right is LiteralNode { Value: string expected }
            && actual == expected;
    }
}
