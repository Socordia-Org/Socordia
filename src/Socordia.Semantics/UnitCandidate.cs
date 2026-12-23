namespace Socordia.Semantics;

/// <summary>
/// A unit type or unit group that fits after the <c>unit</c> keyword.
/// </summary>
/// <param name="Name">The name of the unit type or group.</param>
/// <param name="Namespace">The namespace that declares the unit, when there is one.</param>
/// <param name="IsGroup">Whether the candidate is a unit group rather than a unit type.</param>
/// <param name="Declaration">The declaration text shown in the completion list.</param>
public sealed record UnitCandidate(string Name, string? Namespace, bool IsGroup, string Declaration);
