namespace Socordia.CodeAnalysis.Operators;

// An operator is declared with a readable name (`operator func add(...)`), while the runtime looks for the
// CIL name (`op_Addition`). This table bridges both and matches learn/extended/operator-overloading.md.
public static class OperatorNames
{
    private static readonly Dictionary<string, string> CilNames = new(StringComparer.Ordinal)
    {
        // Arithmetic
        ["add"] = "op_Addition",
        ["sub"] = "op_Subtraction",
        ["mul"] = "op_Multiply",
        ["div"] = "op_Division",
        ["mod"] = "op_Modulus",
        ["neg"] = "op_UnaryNegation",
        ["percentage"] = "op_Percentage",

        // Compound assignment, which takes precedence over the operator it shortens
        ["add_assign"] = "op_AdditionAssignment",
        ["sub_assign"] = "op_SubtractionAssignment",
        ["mul_assign"] = "op_MultiplyAssignment",
        ["div_assign"] = "op_DivisionAssignment",

        // Bitwise and logical
        ["exclusive_or"] = "op_ExclusiveOr",
        ["bitwise_and"] = "op_BitwiseAnd",
        ["bitwise_or"] = "op_BitwiseOr",
        ["and"] = "op_BitwiseAnd",
        ["or"] = "op_BitwiseOr",
        ["left_shift"] = "op_LeftShift",
        ["right_shift"] = "op_RightShift",
        ["power"] = "op_Exponentiation",
        ["bitwise_not"] = "op_OnesComplement",
        ["logical_not"] = "op_LogicalNot",

        // Comparisons
        ["equality"] = "op_Equality",
        ["inequality"] = "op_Inequality",
        ["approx_equality"] = "op_ApproxEquality",
        ["less_than"] = "op_LessThan",
        ["greater_than"] = "op_GreaterThan",
        ["less_equal"] = "op_LessThanOrEqual",
        ["greater_equal"] = "op_GreaterThanOrEqual",

        // Memory and other
        ["deref"] = "op_Deref",
        ["addrof"] = "op_AddressOf",
        ["unpacking"] = "op_Unpacking",
        ["default"] = "op_Default",
        ["none"] = "op_None",

        // Casts
        ["implicit"] = "op_Implicit",
        ["explicit"] = "op_Explicit"
    };

    // The symbol an operator is written with, for the readable names that have one. Compound assignment and the names
    // without a symbol (`default`, `implicit`, `explicit`, ...) have none and are not listed.
    private static readonly Dictionary<string, string> Symbols = new(StringComparer.Ordinal)
    {
        ["add"] = "+",
        ["sub"] = "-",
        ["mul"] = "*",
        ["div"] = "/",
        ["mod"] = "%",
        ["neg"] = "-",
        ["percentage"] = "%",
        ["exclusive_or"] = "^",
        ["bitwise_and"] = "&",
        ["bitwise_or"] = "|",
        ["and"] = "&&",
        ["or"] = "||",
        ["left_shift"] = "<<",
        ["right_shift"] = ">>",
        ["power"] = "**",
        ["bitwise_not"] = "~",
        ["logical_not"] = "!",
        ["equality"] = "==",
        ["inequality"] = "!=",
        ["approx_equality"] = "~==",
        ["less_than"] = "<",
        ["greater_than"] = ">",
        ["less_equal"] = "<=",
        ["greater_equal"] = ">=",
        ["deref"] = "*",
        ["addrof"] = "&"
    };

    // The symbol of an operator function's readable name, such as `+` for `add`, or null when the name has none.
    public static string? SymbolOf(string name) => Symbols.GetValueOrDefault(name);

    public static bool TryGetCilName(string name, out string cilName) => CilNames.TryGetValue(name, out cilName!);

    public static bool IsOperatorName(string name) => CilNames.ContainsKey(name);

    // Every name an operator function can have, in the order of the table.
    public static IEnumerable<string> AllNames => CilNames.Keys;
}
