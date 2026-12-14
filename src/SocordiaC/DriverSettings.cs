namespace SocordiaC;

public class DriverSettings : LanguageSdk.Templates.Core.DriverSettings
{
    // Compiled assemblies whose units and types the source may use.
    [CommandLine.Option("reference", Separator = ';', HelpText = "Compiled assembly to reference.")]
    public IEnumerable<string>? References { get; set; } = new List<string>();

    // Assemblies with analyzers (IDiagnosticAnalyzer) that run over the source and report diagnostics.
    [CommandLine.Option("analyzer", Separator = ';', HelpText = "Assembly with diagnostic analyzers to run.")]
    public IEnumerable<string>? Analyzers { get; set; } = new List<string>();

    // Namespace the types of the referenced assembly were compiled into (its --root-namespace).
    [CommandLine.Option("reference-namespace", Separator = ';', HelpText = "Namespace of each referenced assembly.")]
    public IEnumerable<string>? ReferenceNamespaces { get; set; } = new List<string>();

    // The modules of the base library, imported into every compilation, so their units, rules, macros and mixins need
    // no `import`. They only take effect when the base library is referenced. A mixin is found through the library
    // that carries its source, so it needs no import either way; the module is listed so the namespace belongs to every
    // compilation like the other two.
    public static readonly IReadOnlyList<string> DefaultImports =
        ["Socordia.Base", "Socordia.Base.Units", "Socordia.Base.Macros", "Socordia.Base.Mixins"];

    [CommandLine.Option("no-default-imports", HelpText = "Do not import Socordia.Base, Socordia.Base.Units, Socordia.Base.Macros and Socordia.Base.Mixins.")]
    public bool NoDefaultImports { get; set; }

    // The referenced namespaces with the default imports added, unless they are turned off.
    public IEnumerable<string> EffectiveReferenceNamespaces()
    {
        var namespaces = (ReferenceNamespaces ?? []).ToList();
        if (!NoDefaultImports)
        {
            namespaces.AddRange(DefaultImports.Where(ns => !namespaces.Contains(ns)));
        }

        return namespaces;
    }
}