using Socordia.CodeAnalysis;
using Socordia.CodeAnalysis.AST;
using Socordia.Semantics.Library;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics;

// The snapshot of documents and referenced libraries the models are asked about. The units are parsed once by the
// host and bound lazily per query; the index of library members is shared with the compiler and the language server.
public sealed class SemanticCompilation : ISemanticCompilation
{
    private readonly IReadOnlyList<CompilationUnit> _units;
    private readonly IReadOnlyList<string> _assemblies;
    private readonly Dictionary<string, CompilationUnit> _byName = new(StringComparer.Ordinal);

    public SemanticCompilation(IEnumerable<CompilationUnit> units, IEnumerable<string>? assemblies = null,
        string? baseLibraryPath = null)
    {
        if (baseLibraryPath is not null)
            LibraryIndex.ConfigureBaseLibrary(baseLibraryPath);

        _units = units.ToList();
        _assemblies = (assemblies ?? []).ToList();

        foreach (var unit in _units)
            _byName[unit.Document.Name] = unit;
    }

    public IReadOnlyList<CompilationUnit> Units => _units;
    public IReadOnlyList<string> Assemblies => _assemblies;
    public IReadOnlyList<DocumentId> Documents => _units.Select(DocumentId.Of).ToList();

    public SemanticModel GetModel(DocumentId document) => GetModel(document, [], 0);

    public SemanticModel GetModel(DocumentId document, IReadOnlyList<AstNode> matchings, int offset)
    {
        if (!_byName.TryGetValue(document.Name, out var unit))
            throw new ArgumentException($"No document named '{document.Name}' is part of the compilation.", nameof(document));

        return new SemanticModel(this, unit, matchings, offset);
    }

    public SemanticModel GetModel(CompilationUnit unit, IReadOnlyList<AstNode>? matchings = null, int offset = 0) =>
        new(this, unit, matchings ?? [], offset);
}
