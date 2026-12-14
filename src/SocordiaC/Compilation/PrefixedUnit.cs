using Socordia.CodeAnalysis.AST;

namespace SocordiaC.Compilation;

// A unit the compiler synthesized from a prefixed name: `kW` is the type `KiloWatt`, a thousand `W`. Its rules multiply
// and divide by the factor of the prefix, so it converts to the unit the prefix is put on.
public sealed class PrefixedUnit(string name, string typeName, string ns, string restName, double factor, AstNode origin)
{
    // The name as written, `kW`.
    public string Name { get; } = name;

    // The type the name denotes, `KiloWatt`.
    public string TypeName { get; } = typeName;

    public string Namespace { get; } = ns;

    // The unit the prefix is put on, `W`.
    public string RestName { get; } = restName;

    // The factor of the prefix: 1000 for Kilo, 0.001 for Milli.
    public double Factor { get; } = factor;

    // The first node that used the name. Its document supplies the imports, and its position the diagnostics.
    public AstNode Origin { get; } = origin;
}