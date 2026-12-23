using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using ClrType = System.Type;

namespace Socordia.Semantics.Symbols;

/// <summary>
/// A member of a type: a field, property, event, method or constructor, whether declared in source or reflected from a
/// library. Extension members come from an implement block of the type.
/// </summary>
public sealed class MemberSymbol : Symbol
{
    /// <summary>
    /// Creates a member symbol.
    /// </summary>
    /// <param name="name">The member name.</param>
    /// <param name="kind">The kind of member.</param>
    /// <param name="access">Whether the member is accessed through an instance or the type.</param>
    /// <param name="containingType">The type the member belongs to.</param>
    /// <param name="declaration">The source declaration, when the member is declared in a document.</param>
    /// <param name="unit">The source unit that contains the declaration.</param>
    /// <param name="type">The member type, for fields, properties and similar members.</param>
    /// <param name="isPrivate">Whether the member is private to its declaring type.</param>
    /// <param name="mixin">The mixin that generated the member, when it came from a mixin.</param>
    /// <param name="clrType">The library type that declares or represents the member.</param>
    /// <param name="clrMember">The reflected library member this symbol stands for.</param>
    /// <param name="parameters">The parameters of a callable member.</param>
    /// <param name="isExtension">Whether an implement block added the member to the type.</param>
    public MemberSymbol(string name, SymbolKind kind, MemberAccessKind access, TypeSymbol? containingType,
        AstNode? declaration = null, CompilationUnit? unit = null, TypeSymbol? type = null, bool isPrivate = false,
        MixinDeclaration? mixin = null, ClrType? clrType = null, MemberInfo? clrMember = null,
        IReadOnlyList<ParameterSymbol>? parameters = null, bool isExtension = false)
        : base(name, kind, declaration, unit, type, containingType, access == MemberAccessKind.Static, isPrivate,
            mixin, clrType, clrMember, parameters)
    {
        Access = access;
        IsExtension = isExtension;
    }

    /// <summary>
    /// Whether the member is accessed through an instance or through the type itself.
    /// </summary>
    public MemberAccessKind Access { get; }

    /// <summary>
    /// <see langword="true"/> for a member an implement block adds to a type declared elsewhere.
    /// </summary>
    public bool IsExtension { get; }
}
