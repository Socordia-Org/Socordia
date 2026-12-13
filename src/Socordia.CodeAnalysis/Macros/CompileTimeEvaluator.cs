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

    // Picks the branch whose condition holds. `else if` is an else block holding another if, so it is chosen in turn.
    private static Block? Choose(IfStatement branch, IReadOnlyDictionary<string, string> argumentTypes)
    {
        return Holds(branch.Condition, argumentTypes) == true ? branch.Body : branch.ElseBlock;
    }

    // Evaluates a compile-time condition: `#typeof(p) == "T"` and `!=`, the literals `true` and `false`, `isDebug`,
    // and `!`, `&&` and `||` over these. Null when the condition is not known at compile time.
    private static bool? Holds(AstNode condition, IReadOnlyDictionary<string, string> argumentTypes)
    {
        switch (condition)
        {
            case LiteralNode { Value: bool value }:
                return value;

            case Identifier { Name: "isDebug" }:
                return argumentTypes.TryGetValue(IsDebugKey, out var debug) ? debug == "true" : null;

            case UnaryOperatorExpression { Operator: "!" } not:
                return !Holds(not.Operand, argumentTypes);

            case BinaryOperatorExpression { Operator: "&&" } and:
                return Holds(and.Left, argumentTypes) is { } l1 && Holds(and.Right, argumentTypes) is { } r1
                    ? l1 && r1
                    : null;

            case BinaryOperatorExpression { Operator: "||" } or:
                return Holds(or.Left, argumentTypes) is { } l2 && Holds(or.Right, argumentTypes) is { } r2
                    ? l2 || r2
                    : null;

            case BinaryOperatorExpression { Operator: "==" or "!=" } compare:
                var same = TypeEquals(compare.Left, compare.Right, argumentTypes)
                    ?? TypeEquals(compare.Right, compare.Left, argumentTypes);
                return same is null ? null : compare.Operator == "==" ? same : !same;

            default:
                return null;
        }
    }

    // The key under which the caller passes whether the build is a debug build, as "true" or "false".
    public const string IsDebugKey = "$isDebug";

    // Compares `#typeof(param)` with a type name in quotes. Both the Socordia name (`i32[]`) and the .NET name
    // (`Int32[]`) of a type match.
    private static bool? TypeEquals(AstNode typeOfSide, AstNode nameSide, IReadOnlyDictionary<string, string> argumentTypes)
    {
        if (typeOfSide is not MacroCallExpression { Callee.Name: "typeof" } typeOf || typeOf.ArgumentSources.Count != 1
            || nameSide is not LiteralNode { Value: string expected })
        {
            return null;
        }

        var parameter = typeOf.ArgumentSources[0].Trim().TrimStart('$');
        if (!argumentTypes.TryGetValue(parameter, out var actual))
        {
            return null;
        }

        return Normalize(actual) == Normalize(expected);
    }

    private static readonly Dictionary<string, string> SocordiaNames = new()
    {
        ["Boolean"] = "bool", ["Byte"] = "u8", ["UInt16"] = "u16", ["UInt32"] = "u32", ["UInt64"] = "u64",
        ["SByte"] = "i8", ["Int16"] = "i16", ["Int32"] = "i32", ["Int64"] = "i64", ["Single"] = "f32",
        ["Double"] = "f64", ["Char"] = "char", ["String"] = "string", ["Object"] = "obj", ["Void"] = "none",
    };

    // True when two type names, in Socordia or .NET spelling, name the same type.
    public static bool SameType(string a, string b)
    {
        return Normalize(a) == Normalize(b);
    }

    // A type name in Socordia spelling, with array brackets kept: `Int32[]` and `System.Int32[]` become `i32[]`.
    public static string Normalize(string type)
    {
        var name = type.Trim();
        var suffixStart = name.IndexOf('[');
        var element = suffixStart >= 0 ? name[..suffixStart] : name;
        var suffix = suffixStart >= 0 ? name[suffixStart..] : string.Empty;

        if (element.StartsWith("System.", StringComparison.Ordinal))
        {
            element = element["System.".Length..];
        }

        return (SocordiaNames.TryGetValue(element, out var socordia) ? socordia : element) + suffix;
    }
}
