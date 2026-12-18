using Socordia.CodeAnalysis.AST.TypeNames;

namespace SocordiaC.Compilation;

// The standard tags are declared in Socordia.Base. Their names also identify the built-in semantics the compiler uses
// for exact runtime checks and BCL throw helpers.
public static class StandardTags
{
    private static readonly Dictionary<string, StandardTagKind> _kinds = new(StringComparer.Ordinal)
    {
        ["non_zero"] = StandardTagKind.NonZero,
        ["positive"] = StandardTagKind.Positive,
        ["non_negative"] = StandardTagKind.NonNegative,
        ["negative"] = StandardTagKind.Negative,
        ["non_positive"] = StandardTagKind.NonPositive,
        ["even"] = StandardTagKind.Even,
        ["odd"] = StandardTagKind.Odd,
        ["finite"] = StandardTagKind.Finite,
        ["non_empty"] = StandardTagKind.NonEmpty,
        ["empty"] = StandardTagKind.Empty,
        ["notnull"] = StandardTagKind.NotNull
    };

    public static bool TryKindOf(string name, out StandardTagKind kind) => _kinds.TryGetValue(name, out kind);

    // `empty` and `non_empty` also have declaration-driven collection overloads; only the string declaration carries
    // the built-in semantics, so the overloads are resolved by their base type pattern and `Evaluate` method.
    public static bool IsStandardDeclaration(string name, TypeName baseType, out StandardTagKind kind)
    {
        if (!TryKindOf(name, out kind))
        {
            return false;
        }

        return kind is not (StandardTagKind.NonEmpty or StandardTagKind.Empty)
            || baseType is SimpleTypeName { Name: "string" or "String" };
    }

    // The metadata type a tag declaration compiles to: `non_zero` becomes `TagNonZero`, `port` becomes `TagPort`.
    public static string TypeNameOf(string name) =>
        "Tag" + string.Concat(name.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
}
