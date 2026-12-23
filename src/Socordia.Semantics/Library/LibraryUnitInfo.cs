namespace Socordia.Semantics.Library;

/// <summary>
/// A unit type or unit group a referenced library declares, marked with MeasureAttribute.
/// </summary>
/// <param name="Name">The name of the unit type or group.</param>
/// <param name="Namespace">The namespace that declares the unit, when there is one.</param>
/// <param name="IsGroup">Whether the library declaration is a unit group.</param>
/// <param name="Declaration">The declaration text shown in the completion list.</param>
/// <param name="AssemblyPath">The path of the assembly that declares the unit, when known.</param>
public sealed record LibraryUnitInfo(string Name, string? Namespace, bool IsGroup, string Declaration,
    string? AssemblyPath = null);
