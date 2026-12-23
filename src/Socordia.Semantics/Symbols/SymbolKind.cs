namespace Socordia.Semantics.Symbols;

/// <summary>
/// The kind of a semantic symbol.
/// </summary>
public enum SymbolKind
{
    /// <summary>A symbol whose kind is not known.</summary>
    Unknown,

    /// <summary>A type declaration or library type.</summary>
    Type,

    /// <summary>A top-level or local function.</summary>
    Function,

    /// <summary>A method of a type.</summary>
    Method,

    /// <summary>A constructor.</summary>
    Constructor,

    /// <summary>A property.</summary>
    Property,

    /// <summary>A field.</summary>
    Field,

    /// <summary>An event.</summary>
    Event,

    /// <summary>A parameter of a callable.</summary>
    Parameter,

    /// <summary>A local variable.</summary>
    Local,

    /// <summary>An enum member.</summary>
    EnumMember,

    /// <summary>A unit type.</summary>
    Unit,

    /// <summary>A unit group.</summary>
    UnitGroup,

    /// <summary>A type alias.</summary>
    TypeAlias,

    /// <summary>A mixin.</summary>
    Mixin,

    /// <summary>A macro.</summary>
    Macro,

    /// <summary>A delegate type.</summary>
    Delegate,

    /// <summary>A print or println alias.</summary>
    Alias,

    /// <summary>A member of a library type.</summary>
    LibraryMember
}
