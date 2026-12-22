namespace Socordia.Semantics;

// A unit type or unit group that fits after the `unit` keyword.
public sealed record UnitCandidate(string Name, string? Namespace, bool IsGroup, string Declaration);
