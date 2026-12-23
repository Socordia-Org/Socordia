using Socordia.CodeAnalysis.AST;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Types;
using ClrType = System.Type;

namespace Socordia.Semantics.Symbols;

/// <summary>
/// A type as the source writes it: a primitive (<c>i32</c>), a declared type (<c>Point</c>, <c>List&lt;Point&gt;</c>), a
/// library type or a unit (<c>unit mA</c>). Equality is by the display text, so symbols compare across documents of
/// one snapshot.
/// </summary>
public sealed class TypeSymbol : IEquatable<TypeSymbol>
{
    /// <summary>
    /// Creates a type symbol.
    /// </summary>
    /// <param name="display">The type name as source writes it.</param>
    /// <param name="kind">The kind of the type.</param>
    /// <param name="namespace">The declaring namespace, for a library type.</param>
    /// <param name="assembly">The declaring assembly, for a library type.</param>
    /// <param name="typeArguments">The type arguments of a generic type.</param>
    /// <param name="clrType">The reflected library type this symbol represents.</param>
    /// <param name="units">The unit names of a unit type.</param>
    /// <param name="members">The member types of a disjunction type.</param>
    public TypeSymbol(string display, TypeSymbolKind kind = TypeSymbolKind.Unknown, string? @namespace = null,
        string? assembly = null, IReadOnlyList<TypeSymbol>? typeArguments = null, ClrType? clrType = null,
        IReadOnlyList<string>? units = null, IReadOnlyList<TypeSymbol>? members = null)
    {
        Display = display;
        Kind = kind;
        Namespace = @namespace;
        Assembly = assembly;
        TypeArguments = typeArguments ?? [];
        ClrType = clrType;
        Units = units ?? [];

        if (members is null && DisjunctionTypeNames.TryParse(display, out var memberNames))
            members = memberNames.Select(name => new TypeSymbol(DisjunctionTypeNames.StripParentheses(name))).ToList();

        Members = members ?? [];
    }

    /// <summary>
    /// The type name as source writes it.
    /// </summary>
    public string Display { get; }

    /// <summary>
    /// The simple name without its qualification, type arguments or unit keyword.
    /// </summary>
    public string Name
    {
        get
        {
            if (Kind == TypeSymbolKind.Disjunction || Members.Count > 0)
                return Display;

            if (Display.StartsWith("unit ", StringComparison.Ordinal))
                return Display["unit ".Length..];

            var withoutArguments = NameText.WithoutTypeArguments(Display);
            return TypeNameSyntax.LastSegment(withoutArguments).Trim();
        }
    }

    /// <summary>The kind of the type.</summary>
    public TypeSymbolKind Kind { get; }

    /// <summary>The namespace that declares the type, for a declared or library type.</summary>
    public string? Namespace { get; }

    /// <summary>The assembly that declares the type, for a library type.</summary>
    public string? Assembly { get; }

    /// <summary>The type arguments of a generic type.</summary>
    public IReadOnlyList<TypeSymbol> TypeArguments { get; }

    /// <summary>The reflected library type this symbol represents, when it is a library type.</summary>
    public ClrType? ClrType { get; }

    /// <summary>The unit names of a unit type.</summary>
    public IReadOnlyList<string> Units { get; }

    /// <summary>The member types of a disjunction type, in written order.</summary>
    public IReadOnlyList<TypeSymbol> Members { get; }

    /// <summary>Whether the type is reflected from a referenced library.</summary>
    public bool IsLibrary => ClrType is not null;

    /// <summary>Whether the type is a built-in primitive.</summary>
    public bool IsPrimitive => Kind == TypeSymbolKind.Primitive;

    /// <summary>
    /// Creates a type symbol from its display text and kind.
    /// </summary>
    /// <param name="display">The type name as source writes it.</param>
    /// <param name="kind">The kind of the type.</param>
    public static TypeSymbol FromName(string display, TypeSymbolKind kind = TypeSymbolKind.Unknown) => new(display, kind);

    /// <summary>
    /// Compares two type symbols by their display text.
    /// </summary>
    /// <param name="other">The other type symbol.</param>
    public bool Equals(TypeSymbol? other) => other is not null && string.Equals(Display, other.Display, StringComparison.Ordinal);

    /// <summary>
    /// Compares this type symbol with another object.
    /// </summary>
    /// <param name="obj">The object to compare.</param>
    public override bool Equals(object? obj) => obj is TypeSymbol other && Equals(other);

    /// <summary>
    /// Returns a hash code based on the display text.
    /// </summary>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Display);

    /// <summary>
    /// Returns the display text of the type.
    /// </summary>
    public override string ToString() => Display;
}
