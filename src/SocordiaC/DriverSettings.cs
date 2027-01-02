using Socordia.LSP.Core;
using Socordia.Semantics.Library;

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

    // The modules of the base library, imported into every compilation, so their units, rules, macros, mixins and the
    // extension methods of the runtime's tuples and BigInteger need no `import`. They only take effect when the base
    // library is referenced. A mixin is found through the library that carries its source, so it needs no import either
    // way; the module is listed so the namespace belongs to every compilation like the other two.
    public static readonly IReadOnlyList<string> DefaultImports = ModuleNames.DefaultImports;

    [CommandLine.Option("no-default-imports", HelpText = "Do not import Socordia.Base and its submodules, System.Collections.Immutable or Socordia.Core.Units.")]
    public bool NoDefaultImports { get; set; }

    // The target framework of the output. Language features that need a newer runtime are rejected for older targets.
    [CommandLine.Option("target-framework", Default = "net11.0", HelpText = "Target framework of the output, for example net11.0.")]
    public string TargetFramework { get; set; } = "net11.0";

    // The language version: `latest` (the default), `experimental`, or a number that selects the features up to it.
    [CommandLine.Option("lang-version", Default = "latest", HelpText = "Language version: latest, experimental, or a number.")]
    public string LangVersion { get; set; } = "latest";

    // The kind of output, as MSBuild's OutputType: a library needs no entry point, every other project must declare a
    // free function `main`.
    [CommandLine.Option("output-type", Default = "Exe", HelpText = "Output type: Exe (requires a free function main) or Library.")]
    public string OutputType { get; set; } = "Exe";

    [CommandLine.Option("library", HelpText = "Compile as a library, same as --output-type Library.")]
    public bool Library { get; set; }

    // Writes the documentation comments to an XML file next to the assembly, named after it, as C# does.
    [CommandLine.Option("documentation", HelpText = "Write the documentation comments to an XML file next to the assembly.")]
    public bool Documentation { get; set; }

    // `text` writes the diagnostics to stderr; `json` writes one JSON document to stdout (used by `scc check`).
    [CommandLine.Option("error-format", Default = "text", HelpText = "Diagnostic format: text or json.")]
    public string ErrorFormat { get; set; } = "text";

    // Set by `scc check`: the source is checked, but no assembly, reference assembly or documentation is written.
    public bool CheckOnly { get; set; }

    // Warning levels, as MSBuild's TreatWarningsAsErrors, WarningsAsErrors and NoWarn. They change warnings only; an
    // error is never dropped. See DiagnosticPolicy.
    [CommandLine.Option("treat-warnings-as-errors", HelpText = "Report every warning as an error.")]
    public bool TreatWarningsAsErrors { get; set; }

    [CommandLine.Option("warn-as-error", Separator = ';', HelpText = "Warning IDs to report as errors.")]
    public IEnumerable<string>? WarningsAsErrors { get; set; } = new List<string>();

    [CommandLine.Option("nowarn", Separator = ';', HelpText = "Warning IDs to suppress.")]
    public IEnumerable<string>? NoWarn { get; set; } = new List<string>();

    public bool IsLibrary => Library || string.Equals(OutputType, "Library", StringComparison.OrdinalIgnoreCase);

    // Writes a reference assembly next to the output: the public API with no implementation, so a project that
    // references it rebuilds only when that API changes.
    [CommandLine.Option("emit-ref", HelpText = "Also write a reference assembly with the public API and no implementation.")]
    public bool EmitReference { get; set; }

    // Prints the intermediate representation of every compiled method to standard output instead of writing an
    // assembly, reference assembly or documentation.
    [CommandLine.Option("emit-ir", HelpText = "Print the IR of every compiled method to standard output instead of writing output files.")]
    public bool EmitIr { get; set; }

    [CommandLine.Option("print-ir", HelpText = "Alias for --emit-ir. Can be combined with --print-ast.")]
    public bool PrintIr { get; set; }

    [CommandLine.Option("print-ast", HelpText = "Print the parsed syntax trees before rewriting instead of writing output files.")]
    public bool PrintAst { get; set; }

    [CommandLine.Option("debug-mixin-expansion", HelpText = "Trace expansion of the named mixin.")]
    public string? DebugMixinExpansion { get; set; }

    [CommandLine.Option("target", HelpText = "Target type to trace (qualified name or final segment).")]
    public string? DebugMixinTarget { get; set; }

    [CommandLine.Option("format", Default = "text", HelpText = "Mixin trace format: text or json.")]
    public string DebugMixinFormat { get; set; } = "text";

    [CommandLine.Option("verbose", HelpText = "Include non-selected rules and filtered events in the mixin trace.")]
    public bool DebugMixinVerbose { get; set; }

    internal bool ShouldPrintIr => EmitIr || PrintIr;
    internal bool PrintOnly => PrintAst || ShouldPrintIr;

    // The referenced namespaces with the default imports added, unless they are turned off.
    public IEnumerable<string> EffectiveReferenceNamespaces()
    {
        var namespaces = (ReferenceNamespaces ?? []).ToList();
        if (!NoDefaultImports)
        {
            // The base library and every namespace the base library declares below it, so a new one needs no edit here.
            var defaults = DefaultImports
                .Concat(LibraryIndex.KnownNamespaces([LooseProgram.BaseLibraryPath()])
                    .Where(ModuleNames.IsDefaultModule));

            namespaces.AddRange(defaults.Where(ns => !namespaces.Contains(ns)).Distinct());
        }

        return namespaces;
    }
}