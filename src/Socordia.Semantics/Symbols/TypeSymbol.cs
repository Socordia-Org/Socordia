using Socordia.CodeAnalysis.AST;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Types;
using ClrType = System.Type;

namespace Socordia.Semantics.Symbols;

/// <summary>
/// A type as the source writes it: a primitive (<c>i32</c>), a declared type (<c>Point</c>, <c>List&lt;Point&gt;</c>), a
/// library type or a unit (<c>unit mA</c>). Resolved types compare by definition and type arguments, not presentation.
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
    /// <param name="declaration">The source definition, when bound to a declaration.</param>
    /// <param name="definitionName">The metadata name for a definition that has no source or reflection object.</param>
    public TypeSymbol(string display, TypeSymbolKind kind = TypeSymbolKind.Unknown, string? @namespace = null,
        string? assembly = null, IReadOnlyList<TypeSymbol>? typeArguments = null, ClrType? clrType = null,
        IReadOnlyList<string>? units = null, IReadOnlyList<TypeSymbol>? members = null, AstNode? declaration = null,
        string? definitionName = null)
    {
        Display = display;
        Kind = kind;
        Namespace = @namespace;
        Assembly = assembly;
        TypeArguments = typeArguments?.ToArray() ?? [];
        ClrType = clrType;
        Units = units?.ToArray() ?? [];
        Declaration = declaration;
        DefinitionName = definitionName;
        if (kind == TypeSymbolKind.Primitive)
            PrimitiveName = clrType is not null && PrimitiveTypeNames.TryGetName(clrType, out var name) ? name : display;
        else if (PrimitiveTypeNames.IsPrimitive(display) && kind == TypeSymbolKind.Unknown)
            PrimitiveName = display;

        if (members is null && DisjunctionTypeNames.TryParse(display, out var memberNames))
            members = memberNames.Select(name => new TypeSymbol(DisjunctionTypeNames.StripParentheses(name))).ToList();

        Members = members?.ToArray() ?? [];
    }

    /// <summary>The source node that defines this type, when it is bound to one.</summary>
    public AstNode? Declaration { get; }

    private string? DefinitionName { get; }
    private string? PrimitiveName { get; }

    private ClrType? ClrDefinition => ClrType is { IsGenericType: true } type ? type.GetGenericTypeDefinition() : ClrType;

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
    /// Compares type identities. Unbound types can only be compared using their available name and context.
    /// </summary>
    /// <param name="other">The other type symbol.</param>
    public bool Equals(TypeSymbol? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (other is null)
            return false;
        if (PrimitiveName is not null || other.PrimitiveName is not null)
            return PrimitiveName == other.PrimitiveName;
        if (Members.Count != 0 || other.Members.Count != 0)
            return Members.ToHashSet().SetEquals(other.Members);
        if (!TypeArguments.SequenceEqual(other.TypeArguments))
            return false;
        if (Declaration is not null || other.Declaration is not null)
            return ReferenceEquals(Declaration, other.Declaration);
        if (ClrType is not null || other.ClrType is not null)
            return ClrDefinition == other.ClrDefinition;
        return Kind == other.Kind && Namespace == other.Namespace && Assembly == other.Assembly &&
               (DefinitionName ?? Display) == (other.DefinitionName ?? other.Display) && Units.SequenceEqual(other.Units);
    }

    /// <summary>
    /// Compares this type symbol with another object.
    /// </summary>
    /// <param name="obj">The object to compare.</param>
    public override bool Equals(object? obj) => obj is TypeSymbol other && Equals(other);

    /// <summary>
    /// Returns a hash code consistent with the type identity.
    /// </summary>
    public override int GetHashCode()
    {
        if (PrimitiveName is not null)
            return StringComparer.Ordinal.GetHashCode(PrimitiveName);

        var hash = new HashCode();
        if (Members.Count != 0)
        {
            foreach (var memberHash in Members.Distinct().Select(member => member.GetHashCode()).Order())
                hash.Add(memberHash);
            return hash.ToHashCode();
        }

        if (Declaration is not null)
            hash.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Declaration));
        else if (ClrDefinition is { } clr)
            hash.Add(clr);
        else
        {
            hash.Add(Kind);
            hash.Add(Namespace, StringComparer.Ordinal);
            hash.Add(Assembly, StringComparer.Ordinal);
            hash.Add(DefinitionName ?? Display, StringComparer.Ordinal);
            foreach (var unit in Units)
                hash.Add(unit, StringComparer.Ordinal);
        }
        foreach (var argument in TypeArguments)
            hash.Add(argument);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Returns the display text of the type.
    /// </summary>
    public override string ToString() => Display;
}
