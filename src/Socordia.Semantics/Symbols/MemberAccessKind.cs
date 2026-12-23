namespace Socordia.Semantics.Symbols;

/// <summary>
/// The access kind of a member or a member query.
/// </summary>
public enum MemberAccessKind
{
    /// <summary>Members accessed through an instance.</summary>
    Instance,

    /// <summary>Members accessed through the type itself.</summary>
    Static,

    /// <summary>Both instance and static members.</summary>
    All
}
