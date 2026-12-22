using ClrType = System.Type;

namespace Socordia.Semantics.Symbols;

// A type as the source writes it: a primitive (`i32`), a declared type (`Point`, `List<Point>`), a library type or a
// unit (`unit mA`). Equality is by the display text, so symbols compare across documents of one snapshot.
public sealed class TypeSymbol : IEquatable<TypeSymbol>
{
    public TypeSymbol(string display, TypeSymbolKind kind = TypeSymbolKind.Unknown, string? @namespace = null,
        string? assembly = null, IReadOnlyList<TypeSymbol>? typeArguments = null, ClrType? clrType = null,
        IReadOnlyList<string>? units = null)
    {
        Display = display;
        Kind = kind;
        Namespace = @namespace;
        Assembly = assembly;
        TypeArguments = typeArguments ?? [];
        ClrType = clrType;
        Units = units ?? [];
    }

    // The type name as source writes it.
    public string Display { get; }

    // The simple name without its qualification, type arguments or unit keyword.
    public string Name
    {
        get
        {
            if (Display.StartsWith("unit ", StringComparison.Ordinal))
                return Display["unit ".Length..];

            var open = Display.IndexOf('<');
            var withoutArguments = open < 0 ? Display : Display[..open];
            var dot = withoutArguments.LastIndexOf('.');
            return (dot < 0 ? withoutArguments : withoutArguments[(dot + 1)..]).Trim();
        }
    }

    public TypeSymbolKind Kind { get; }
    public string? Namespace { get; }
    public string? Assembly { get; }
    public IReadOnlyList<TypeSymbol> TypeArguments { get; }
    public ClrType? ClrType { get; }
    public IReadOnlyList<string> Units { get; }
    public bool IsLibrary => ClrType is not null;
    public bool IsPrimitive => Kind == TypeSymbolKind.Primitive;

    public static TypeSymbol FromName(string display, TypeSymbolKind kind = TypeSymbolKind.Unknown) => new(display, kind);

    public bool Equals(TypeSymbol? other) => other is not null && string.Equals(Display, other.Display, StringComparison.Ordinal);
    public override bool Equals(object? obj) => obj is TypeSymbol other && Equals(other);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Display);
    public override string ToString() => Display;
}
