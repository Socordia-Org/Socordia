using Microsoft.Build.Framework;
using Socordia.CodeAnalysis.Parsing;
using SocordiaC;

namespace Socordia.Build.Tasks;

public class SocordiaBuildTask : LanguageSdk.Templates.Core.BuildTask<DriverSettings>
{
    // Analyzer assemblies the project lists directly, such as one built next to the project.
    public ITaskItem[] Analyzers { get; set; } = [];

    // Analyzer assemblies from NuGet packages, as the SDK resolved them. Only the ones in the socordia folder are kept.
    public ITaskItem[] ResolvedAnalyzers { get; set; } = [];

    // The MSBuild OutputType: Library needs no entry point, every other output type requires a free function main.
    public string OutputType { get; set; } = "Exe";

    // The project's target framework moniker (MSBuild TargetFramework), written into the assembly's TargetFrameworkAttribute
    // and used to gate language features that need a newer runtime.
    public string TargetFramework { get; set; } = "";

    // The language version the project selects (SocordiaLangVersion): latest, experimental, or a number.
    public string LangVersion { get; set; } = "";

    // Whether to write the doc comments to an XML file next to the assembly (GenerateDocumentationFile).
    public bool Documentation { get; set; }

    // Whether to write a reference assembly next to the output (ProduceReferenceAssembly).
    public bool EmitReference { get; set; }

    // The warning levels of the project (TreatWarningsAsErrors, WarningsAsErrors and NoWarn). See DiagnosticPolicy.
    public bool TreatWarningsAsErrors { get; set; }

    // Semicolon-separated warning IDs, as MSBuild writes them.
    public string WarningsAsErrors { get; set; } = "";

    public string NoWarn { get; set; } = "";

    protected override bool Execute(DriverSettings settings)
    {
        settings.Analyzers = [.. Analyzers.Select(item => item.ItemSpec), .. PackageAnalyzers()];
        settings.TreatWarningsAsErrors = TreatWarningsAsErrors;
        settings.WarningsAsErrors = [WarningsAsErrors];
        settings.NoWarn = [NoWarn];
        if (!string.IsNullOrWhiteSpace(OutputType))
            settings.OutputType = OutputType;
        if (!string.IsNullOrWhiteSpace(TargetFramework))
            settings.TargetFramework = TargetFramework;
        if (!string.IsNullOrWhiteSpace(LangVersion))
            settings.LangVersion = LangVersion;
        settings.Documentation = Documentation;
        settings.EmitReference = EmitReference;

        // The resources carry their logical name as metadata; they are added below, not from the plain paths.
        settings.EmbeddedResources = [];
        var driver = Driver.Create(settings);

        // Referenced libraries must be loaded before compilation, so their units and types can be resolved. The
        // runtime's targeting-pack reference assemblies are skipped: the compiler resolves the runtime through its
        // trusted search paths, and loading the reference assemblies would shadow the primitive types Cilica writes
        // into attributes (encoding an enum then turns into a field of an unsupported kind).
        foreach (var reference in ReferencePaths)
        {
            if (IsFrameworkReference(reference.ItemSpec))
                continue;

            driver.ModuleResolver.Load(reference.ItemSpec);
        }

        foreach (var er in EmbeddedResources)
        {
            // LogicalName overrides the name; without one, the compiler names the resource after its file.
            // A compiled .resx arrives as <ManifestResourceName>.resources, so the file name is its name.
            var name = er.GetMetadata("LogicalName");
            if (string.IsNullOrEmpty(name))
            {
                name = Path.GetFileName(er.ItemSpec);
            }

            try
            {
                driver.Compilation.Module.CreateEmbeddedResource(name, File.ReadAllBytes(er.ItemSpec));
            }
            catch (Exception ex)
            {
                Log.LogError(null, null, null, null, 0, 0, 0, 0,
                    $"Cannot embed resource '{er.ItemSpec}': {ex.Message}");
                return false;
            }
        }

        // Compile is async. Block here so the task reports only after the output is written.
        // A compiler crash on invalid input is reported as a build error, not an unhandled exception.
        try
        {
            driver.Compile().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            // The compiler does not say which declaration failed, so the error is attributed to the
            // source file when there is exactly one, and to the project otherwise.
            string[] sources = SourceFiles is null ? [] : [.. SourceFiles.Select(s => s.ItemSpec)];
            var file = sources.Length == 1 ? sources[0] : string.Empty;
            // The stack trace names the line that threw, which the message alone does not.
            Log.LogError(null, null, null, file, 0, 0, 0, 0, $"Compilation failed: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
            return false;
        }

        foreach (var message in driver.Messages)
        {
            // Messages without a position (for example Message.Error(string)) have no document, so log them without a location.
            var file = message.Document?.Name;
            var line = message.Document is null ? 0 : message.Range.StartLineNumber;
            var column = message.Document is null ? 0 : message.Range.StartColumnNumber;

            switch (message.Severity)
            {
                case MessageSeverity.Error:
                    Log.LogError(null, null, null, file, line, column, line, column, message.Text);
                    break;
                case MessageSeverity.Warning:
                    Log.LogWarning(null, null, null, file, line, column, line, column, message.Text);
                    break;
            }
        }

        // MSBuild treats a task that returns true as success, so report failure when errors were logged.
        return !Log.HasLoggedErrors;
    }
    // A reference assembly from the runtime's targeting pack. Its types share identity with the runtime types but would
    // be resolved as declared types instead of primitives when loaded into the compiler's resolver.
    private static bool IsFrameworkReference(string path)
    {
        var normalized = path.Replace('\\', '/');

        return normalized.Contains("/packs/Microsoft.NETCore.App.Ref/", StringComparison.OrdinalIgnoreCase)
               || normalized.Contains("/packs/Microsoft.WindowsDesktop.App.Ref/", StringComparison.OrdinalIgnoreCase)
               || normalized.Contains("/packs/Microsoft.AspNetCore.App.Ref/", StringComparison.OrdinalIgnoreCase);
    }

    // The analyzers a package ships for Socordia: they sit in the analyzers/socordia folder of the package. Analyzers of
    // other languages (C#, VB) are not loaded, since their rules do not describe Socordia code.
    private IEnumerable<string> PackageAnalyzers() =>
        ResolvedAnalyzers.Select(item => item.ItemSpec)
            .Where(path => path.Replace('\\', '/').Contains("/analyzers/socordia/", StringComparison.OrdinalIgnoreCase));
}
