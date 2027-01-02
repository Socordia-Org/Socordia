using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Configuration;

namespace Socordia.LSP.Analysis;

// Gives an analyzer what it needs: the document being analyzed, the namespaces known for a type name, and the
// names a module declares.
public sealed class AnalysisContext(CompilationUnit unit, Func<string, IEnumerable<string>> namespacesOf,
    Func<string, IEnumerable<string>>? namesInModule = null,
    IReadOnlyDictionary<string, string>? options = null,
    IReadOnlyList<CompilationUnit>? units = null,
    ITypeContractProvider? types = null,
    Func<IEnumerable<string>>? knownNamespaces = null)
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

    // Namespaces exported by open documents and referenced assemblies.
    public IEnumerable<string> KnownNamespaces => knownNamespaces?.Invoke()
        .Distinct(StringComparer.Ordinal)
        ?? [];

    // The top-level names a module declares, used to tell whether an import is used.
    public IEnumerable<string> NamesInModule(string module) => namesInModule?.Invoke(module) ?? [];

    public List<Finding> Findings { get; } = [];

    public void Report(DiagnosticDescriptor descriptor, string message, (int Start, int End) span, string? data = null,
        AstNode? node = null, object? payload = null)
    {
        Findings.Add(new Finding(descriptor, message, span, data, node, payload));
    }
}
