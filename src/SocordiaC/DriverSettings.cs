namespace SocordiaC;

public class DriverSettings : LanguageSdk.Templates.Core.DriverSettings
{
    // Macro source files whose macros are available to every program, such as the base library's System.scs.
    [CommandLine.Option("macro-reference", Separator = ';', HelpText = "Macro source file to load before the sources.")]
    public IEnumerable<string>? MacroReferences { get; set; } = new List<string>();

    // Compiled assemblies whose units and types the source may use.
    [CommandLine.Option("reference", Separator = ';', HelpText = "Compiled assembly to reference.")]
    public IEnumerable<string>? References { get; set; } = new List<string>();

    // Namespace the types of the referenced assembly were compiled into (its --root-namespace).
    [CommandLine.Option("reference-namespace", Separator = ';', HelpText = "Namespace of each referenced assembly.")]
    public IEnumerable<string>? ReferenceNamespaces { get; set; } = new List<string>();
}