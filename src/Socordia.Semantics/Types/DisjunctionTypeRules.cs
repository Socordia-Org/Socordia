using Cilica.AsmIO;

namespace Socordia.Semantics.Types;

/// <summary>
/// Identifies anonymous disjunction union types and decides whether a value can be wrapped into one of them.
/// </summary>
public static class DisjunctionTypeRules
{
    /// <summary>
    /// Whether a declared type is an anonymous union generated for a disjunction in source code.
    /// </summary>
    /// <param name="type">The type definition to inspect.</param>
    public static bool IsAnonymousUnion(TypeDef type) =>
        type.Namespace == DisjunctionTypeNames.AnonymousNamespace && DisjunctionTypeNames.IsAnonymousName(type.Name);

    /// <summary>
    /// Whether a union accepts a value of the given type through one of its member constructors. A member that is
    /// itself an anonymous union accepts its own members recursively, so a value of a nested member fits an outer
    /// disjunction.
    /// </summary>
    /// <param name="union">The anonymous union type to inspect.</param>
    /// <param name="from">The type of the value to wrap.</param>
    public static bool Accepts(TypeDef union, TypeDesc from) =>
        union.Methods.Any(method => method.IsConstructor && method.ParamSig.Count == 2
            && (method.ParamSig[1].Type == from
                || (method.ParamSig[1].Type is TypeDef nested && IsAnonymousUnion(nested)
                    && Accepts(nested, from))));
}
