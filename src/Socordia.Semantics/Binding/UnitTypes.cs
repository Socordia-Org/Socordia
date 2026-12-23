using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;

namespace Socordia.Semantics.Binding;

/// <summary>
/// Reads the unit annotations the compiler writes onto unit types, shared so the binder and the diagnostics agree on
/// which types are units, which accept prefixes and which stand for a unit group.
/// </summary>
public static class UnitTypes
{
    private const string AnnotationNamespace = "Socordia.Core.CompilerService";

    /// <summary>
    /// Whether the type is declared as a unit, by carrying the measure annotation.
    /// </summary>
    /// <param name="type">The type to test.</param>
    public static bool IsUnitType(TypeDef type) =>
        type.GetCustomAttribs().Any(a => a.Type is { Namespace: AnnotationNamespace, Name: "MeasureAttribute" });

    /// <summary>
    /// Whether a prefix may be written on this unit: its group is <c>prefixed</c>, which the listener emits as an
    /// annotation, so the answer also holds for a unit of a referenced library.
    /// </summary>
    /// <param name="type">The type to test.</param>
    public static bool AcceptsUnitPrefixes(TypeDef type) =>
        type.GetCustomAttribs().Any(a => a.Type is { Namespace: AnnotationNamespace, Name: "PrefixedAttribute" });

    /// <summary>
    /// Whether the type is the base unit of the unit group with the given name. The name travels as an annotation, so
    /// the group name is a type name in any module that imports the one that declared it.
    /// </summary>
    /// <param name="type">The type to test.</param>
    /// <param name="groupName">The group name as written in source.</param>
    public static bool StandsForUnitGroup(TypeDef type, string groupName) =>
        type.GetCustomAttribs().Any(a => a.Type is { Namespace: AnnotationNamespace, Name: "UnitGroupAttribute" }
                                          && a.Args is [string name] && name == groupName);

    /// <summary>
    /// Resolves a written unit name that carries a prefix: <c>kW</c> is the unit <c>KiloWatt</c> the prefix pass built.
    /// The caller looks the written name up plainly first, so a declared unit always wins over the prefixed one.
    /// </summary>
    /// <param name="unitName">The unit name as written in source.</param>
    /// <param name="findType">Looks a type name up in the scope of the use.</param>
    public static TypeDef? FindPrefixedUnit(string unitName, Func<string, TypeDef?> findType)
    {
        if (!UnitPrefixes.TryDecompose(unitName, out var prefix, out var rest))
        {
            return null;
        }

        return findType(UnitPrefixes.PrefixedTypeName(prefix, rest)) is { } type && IsUnitType(type) ? type : null;
    }
}
