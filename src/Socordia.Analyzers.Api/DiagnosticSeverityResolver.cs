using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Analysis;

namespace Socordia.LSP.Configuration;

// A finding together with the severity the file's .editorconfig gives its rule.
public sealed record ResolvedFinding(Finding Finding, ConfiguredSeverity Severity);

// Works out the severity of a rule in a file. The first key that holds a valid value wins, in this order:
//   1. <prefix>_diagnostic.<ID>.severity
//   2. <prefix>_analyzer_diagnostic.category-<Category>.severity
//   3. <prefix>_analyzer_diagnostic.severity
//   4. the default of the rule, derived from its descriptor
public sealed class DiagnosticSeverityResolver(IEditorConfigOptionsProvider options)
{
    // The language part of the keys. Set once at startup if a language uses another prefix.
    public string LanguagePrefix { get; set; } = "socordia";

    // The .editorconfig properties that apply to the file, so an analyzer can read the settings of its own rules.
    public IReadOnlyDictionary<string, string> OptionsOf(string filePath) => options.GetOptions(filePath);

    public ConfiguredSeverity Resolve(DiagnosticDescriptor descriptor, string filePath)
    {
        var values = options.GetOptions(filePath);

        foreach (var key in CandidateKeys(descriptor))
        {
            if (values.TryGetValue(key, out var raw) && TryParse(raw, out var severity))
                return severity;
        }

        return DefaultOf(descriptor);
    }

    private IEnumerable<string> CandidateKeys(DiagnosticDescriptor descriptor)
    {
        yield return $"{LanguagePrefix}_diagnostic.{descriptor.Id}.severity";

        if (!string.IsNullOrWhiteSpace(descriptor.Category))
            yield return $"{LanguagePrefix}_analyzer_diagnostic.category-{descriptor.Category}.severity";

        yield return $"{LanguagePrefix}_analyzer_diagnostic.severity";
    }

    // Keys and values are case-insensitive. An unknown value is not an error: it is skipped, so a lower priority applies.
    public static bool TryParse(string? raw, out ConfiguredSeverity severity)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "none":
                severity = ConfiguredSeverity.None;
                return true;
            case "silent":
                severity = ConfiguredSeverity.Silent;
                return true;
            case "suggestion":
                severity = ConfiguredSeverity.Suggestion;
                return true;
            case "warning":
                severity = ConfiguredSeverity.Warning;
                return true;
            case "error":
                severity = ConfiguredSeverity.Error;
                return true;
            default:
                severity = default;
                return false;
        }
    }

    // A rule can declare its own default. Otherwise informational rules have no level of their own in the editor, so
    // they default to a suggestion rather than an error.
    public static ConfiguredSeverity DefaultOf(DiagnosticDescriptor descriptor) =>
        descriptor.DefaultLevel ?? (descriptor.Severity switch
        {
            MessageSeverity.Error => ConfiguredSeverity.Error,
            MessageSeverity.Warning => ConfiguredSeverity.Warning,
            _ => ConfiguredSeverity.Suggestion
        });
}
