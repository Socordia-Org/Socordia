using Socordia.CodeAnalysis.AST;

namespace Socordia.CodeAnalysis.Mixins.Scripting;

// Compares written type names and decides which conversions lose nothing.
internal static class ScriptTypeNames
{
    private static readonly Dictionary<string, string[]> Widenings = new(StringComparer.Ordinal)
    {
        ["i8"] = ["i16", "i32", "i64", "f32", "f64", "decimal"],
        ["u8"] = ["i16", "u16", "i32", "u32", "i64", "u64", "f32", "f64", "decimal"],
        ["i16"] = ["i32", "i64", "f32", "f64", "decimal"],
        ["u16"] = ["i32", "u32", "i64", "u64", "f32", "f64", "decimal"],
        ["i32"] = ["i64", "f64", "decimal"],
        ["u32"] = ["i64", "u64", "f64", "decimal"],
        ["i64"] = ["decimal"],
        ["u64"] = ["decimal"],
        ["f32"] = ["f64"]
    };

    private static readonly Dictionary<string, string> ConvertMethods = new(StringComparer.Ordinal)
    {
        ["i16"] = "ToInt16", ["u16"] = "ToUInt16", ["i32"] = "ToInt32", ["u32"] = "ToUInt32", ["i64"] = "ToInt64",
        ["u64"] = "ToUInt64", ["f32"] = "ToSingle", ["f64"] = "ToDouble", ["decimal"] = "ToDecimal"
    };

    private static readonly string[] Primitives =
        ["bool", "char", "i8", "u8", "i16", "u16", "i32", "u32", "i64", "u64", "f32", "f64", "decimal"];

    // `System.Int32` and `i32`, and `System.DateTime` and `DateTime`, name the same type.
    public static string Normalize(string name)
    {
        name = name.Trim();

        // `T[]` is an immutable array and `mut T[]` a mutable one, so the two are different types.
        if (name.EndsWith("[]", StringComparison.Ordinal))
            return (IsMutableArray(name) ? "mut " : string.Empty) + Normalize(WithoutMutable(name)[..^2]) + "[]";

        if (NameText.TryGetTypeArguments(name, out var arguments))
            return Normalize(NameText.WithoutTypeArguments(name)) + "<"
                + string.Join(",", arguments.Select(Normalize)) + ">";

        if (ClrTypeNames.TryGetSocordiaName(name.Contains('.') ? name : "System." + name, out var socordia))
            return socordia;

        return NameText.LastSegment(name);
    }

    public static bool Same(string left, string right) => Normalize(left) == Normalize(right);

    public static bool IsPrimitive(string name) => Primitives.Contains(Normalize(name));

    // The `System.Convert` method of a lossless numeric conversion, or null when there is none.
    public static string? Widening(string from, string to)
    {
        var target = Normalize(to);

        return Widenings.TryGetValue(Normalize(from), out var targets) && targets.Contains(target)
            ? ConvertMethods[target]
            : null;
    }

    public static bool IsArray(string name) => name.TrimEnd().EndsWith("[]", StringComparison.Ordinal);

    public static bool IsImmutableArray(string name) => IsArray(name) && !IsMutableArray(name.Trim());

    private static bool IsMutableArray(string name) => name.StartsWith("mut ", StringComparison.Ordinal);

    private static string WithoutMutable(string name) => IsMutableArray(name) ? name[4..] : name;

    // The element type of an array or a list, or null for any other type.
    public static string? ElementOf(string name)
    {
        name = name.Trim();

        if (name.EndsWith("[]", StringComparison.Ordinal))
            return WithoutMutable(name)[..^2];

        return NameText.TryGetTypeArguments(name, out var arguments) && arguments.Count == 1
               && NameText.LastSegment(NameText.WithoutTypeArguments(name)) == "List"
            ? arguments[0].Trim()
            : null;
    }
}
