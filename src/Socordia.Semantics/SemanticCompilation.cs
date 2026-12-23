using Socordia.CodeAnalysis;
using Socordia.CodeAnalysis.AST;
using Socordia.Semantics.Library;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics;

/// <summary>
/// The snapshot of documents and referenced libraries the models are asked about. The units are parsed once by the
/// host and bound lazily per query; the index of library members is shared with the compiler and the language server.
/// </summary>
public sealed class SemanticCompilation : ISemanticCompilation
{
    private readonly IReadOnlyList<CompilationUnit> _units;
    private readonly IReadOnlyList<string> _assemblies;
    private readonly Dictionary<string, CompilationUnit> _byName = new(StringComparer.Ordinal);

    /// <summary>
    /// Creates a snapshot from the parsed compilation units and the referenced libraries.
    /// </summary>
    /// <param name="units">The parsed compilation units.</param>
    /// <param name="assemblies">The paths of the referenced assemblies.</param>
    /// <param name="baseLibraryPath">The path of the base library, when it should be configured.</param>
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

    /// <inheritdoc />
    public IReadOnlyList<CompilationUnit> Units => _units;

    /// <inheritdoc />
    public IReadOnlyList<string> Assemblies => _assemblies;

    /// <inheritdoc />
    public IReadOnlyList<DocumentId> Documents => _units.Select(DocumentId.Of).ToList();

    /// <inheritdoc />
    public SemanticModel GetModel(DocumentId document, CancellationToken cancellationToken = default) =>
        GetModel(document, [], 0, cancellationToken);

    /// <inheritdoc />
    public SemanticModel GetModel(DocumentId document, IReadOnlyList<AstNode> matchings, int offset,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!_byName.TryGetValue(document.Name, out var unit))
            throw new ArgumentException($"No document named '{document.Name}' is part of the compilation.", nameof(document));

        return new SemanticModel(this, unit, matchings, offset, cancellationToken);
    }

    /// <inheritdoc />
    public SemanticModel GetModel(CompilationUnit unit, IReadOnlyList<AstNode>? matchings = null, int offset = 0,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new SemanticModel(this, unit, matchings ?? [], offset, cancellationToken);
    }
}
