namespace Socordia.Semantics.Library;

// A unit type or unit group a referenced library declares, marked with MeasureAttribute.
public sealed record LibraryUnitInfo(string Name, string? Namespace, bool IsGroup, string Declaration,
    string? AssemblyPath = null);
