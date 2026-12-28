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
    private readonly string? _baseLibraryPath;
    private readonly Dictionary<string, CompilationUnit> _byName = new(StringComparer.Ordinal);

    /// <summary>
    /// Creates a snapshot from the parsed compilation units and the referenced libraries.
    /// </summary>
    /// <param name="units">The parsed compilation units.</param>
    /// <param name="assemblies">The paths of the referenced assemblies.</param>
    /// <param name="baseLibraryPath">The path of the base library for this compilation, when specified.</param>
    public SemanticCompilation(IEnumerable<CompilationUnit> units, IEnumerable<string>? assemblies = null,
        string? baseLibraryPath = null)
    {
        _baseLibraryPath = baseLibraryPath;
        _units = units.ToList();

        var assemblyList = (assemblies ?? []).ToList();
        if (baseLibraryPath is not null
            && !assemblyList.Any(path => SamePath(path, baseLibraryPath)))
            assemblyList.Add(baseLibraryPath);

        _assemblies = assemblyList;

        foreach (var unit in _units)
            _byName[unit.Document.Name] = unit;
    }

    /// <summary>
    /// Gets the explicit base library path configured for this compilation, if any.
    /// </summary>
    public string? BaseLibraryPath => _baseLibraryPath;

    private static bool SamePath(string left, string right)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        try
        {
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), comparison);
        }
        catch (Exception)
        {
            return string.Equals(left, right, comparison);
        }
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
