namespace Socordia.Semantics.Symbols;

/// <summary>
/// The kind of a <see cref="TypeSymbol"/>.
/// </summary>
public enum TypeSymbolKind
{
    /// <summary>A type whose kind is not known.</summary>
    Unknown,

    /// <summary>A built-in primitive type.</summary>
    Primitive,

    /// <summary>A class declaration.</summary>
    Class,

    /// <summary>A struct declaration.</summary>
    Struct,

    /// <summary>An interface declaration.</summary>
    Interface,

    /// <summary>An enum declaration.</summary>
    Enum,

    /// <summary>A union declaration.</summary>
    Union,

    /// <summary>An inline disjunction type such as <c>string | i32</c>, lowered to an anonymous union.</summary>
    Disjunction,

    /// <summary>A bit-field declaration.</summary>
    BitField,

    /// <summary>A unit type declaration.</summary>
    Unit,

    /// <summary>A unit group declaration.</summary>
    UnitGroup,

    /// <summary>A type alias.</summary>
    TypeAlias,

    /// <summary>A delegate type.</summary>
    Delegate,

    /// <summary>A mixin type.</summary>
    Mixin,

    /// <summary>A pointer type, <c>T*</c>.</summary>
    Pointer,

    /// <summary>A read-only pointer wrapper, <c>ReadonlyPointer&lt;T&gt;</c>, made by <c>fixed</c> over an immutable array.</summary>
    ReadonlyPointer,

    /// <summary>A type reflected from a referenced library.</summary>
    LibraryType
}
