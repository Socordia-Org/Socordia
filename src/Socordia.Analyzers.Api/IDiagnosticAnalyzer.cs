using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// A rule that inspects a compilation unit and reports diagnostics, similar to a Roslyn analyzer.
// Language users implement this interface in their own assembly and reference it from their project.
public interface IDiagnosticAnalyzer
{
    // The diagnostics this analyzer can report. Code fixes are matched to these identifiers.
    IReadOnlyList<DiagnosticDescriptor> SupportedDiagnostics { get; }

    void Analyze(AnalysisContext context);
}

// Category groups related rules, so an .editorconfig can set the severity of all of them at once. DefaultLevel is used
// when no .editorconfig sets the rule; without it the level follows Severity.
public sealed record DiagnosticDescriptor(string Id, string Title, MessageSeverity Severity, string? Category = null,
    ConfiguredSeverity? DefaultLevel = null);

// Gives an analyzer what it needs: the document being analyzed, the namespaces known for a type name, and the
// names a module declares.
public sealed class AnalysisContext(CompilationUnit unit, Func<string, IEnumerable<string>> namespacesOf,
    Func<string, IEnumerable<string>>? namesInModule = null,
    IReadOnlyDictionary<string, string>? options = null,
    IReadOnlyList<CompilationUnit>? units = null,
    ITypeContractProvider? types = null)
{
    public CompilationUnit Unit { get; } = unit;

    // The parsed documents of the project, the current document first when the caller supplies them.
    public IReadOnlyList<CompilationUnit> Units { get; } = units ?? [unit];

    // Resolves contracts of referenced assemblies and other documents. Null when the host cannot resolve types.
    public ITypeContractProvider? Types { get; } = types;

    // Symbol lookup across the project's documents. Null when the host cannot resolve symbols, such as the compiler's
    // own build, so an analyzer that needs it must check for null.
    public ISemanticModel? Semantic { get; init; }

    // The .editorconfig properties that apply to the document, keyed case-insensitively. Empty when none are set.
    public IReadOnlyDictionary<string, string> Options { get; } = options ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    // Namespaces known for a type name, taken from the libraries the document's project references.
    public IEnumerable<string> NamespacesOf(string typeName) => namespacesOf(typeName);

    // The top-level names a module declares, used to tell whether an import is used.
    public IEnumerable<string> NamesInModule(string module) => namesInModule?.Invoke(module) ?? [];

    public List<Finding> Findings { get; } = [];

    public void Report(DiagnosticDescriptor descriptor, string message, (int Start, int End) span, string? data = null,
        AstNode? node = null, object? payload = null)
    {
        Findings.Add(new Finding(descriptor, message, span, data, node, payload));
    }
}

// A diagnostic at a span. Data carries analyzer-specific information a fix needs, such as the namespace to import.
// Node is the declaration the finding is about, so a fix can read its signature without searching the tree again.
// Payload carries a typed plan for fixes that need more than one string.
public sealed record Finding(DiagnosticDescriptor Descriptor, string Message, (int Start, int End) Span, string? Data,
    AstNode? Node = null, object? Payload = null);