using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.LSP.Core;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics.Modules;

/// <summary>
/// A module declaration present in a source document.
/// </summary>
/// <param name="Name">The canonical dotted module name.</param>
/// <param name="Declaration">The parsed module declaration node.</param>
/// <param name="Unit">The compilation unit declaring the module.</param>
/// <param name="Span">The source span of the module declaration when recorded by the parser.</param>
public sealed record ModuleSymbol(
    string Name,
    ModuleDeclaration Declaration,
    CompilationUnit Unit,
    SourceSpan? Span);

/// <summary>
/// An explicit import directive in a source document.
/// </summary>
/// <param name="Path">The canonical dotted module path (without any trailing <c>.*</c>).</param>
/// <param name="Wildcard">Whether the import ends with <c>.*</c>.</param>
/// <param name="Statement">The parsed import statement node.</param>
/// <param name="Unit">The compilation unit containing the import statement.</param>
/// <param name="PathSpan">The span of the dotted path expression when recorded by the parser.</param>
/// <param name="StatementSpan">The span of the full import statement when recorded by the parser.</param>
public sealed record ModuleImportInfo(
    string Path,
    bool Wildcard,
    ImportStatement Statement,
    CompilationUnit Unit,
    SourceSpan? PathSpan,
    SourceSpan? StatementSpan);

/// <summary>
/// Segment-safe module path matching and import target resolution over a set of compilation units.
/// Mirrors the compiler's module rules: only explicit <c>module</c> declarations define a document's module name;
/// filenames never invent implicit modules.
/// </summary>
public static class ModuleResolution
{
    /// <summary>
    /// Gets the explicit module declaration of a compilation unit, or <see langword="null"/> when the document has none.
    /// </summary>
    public static ModuleSymbol? GetDeclaredModule(CompilationUnit unit)
    {
        var declaration = unit.Declarations.Children.OfType<ModuleDeclaration>().FirstOrDefault();
        var name = declaration?.Canonicalize();
        if (declaration is null || string.IsNullOrEmpty(name))
            return null;

        var span = declaration.Span is { } s ? new SourceSpan(unit.Document.Name, s.Start, s.End) : null;
        return new ModuleSymbol(name, declaration, unit, span);
    }

    /// <summary>
    /// Gets the explicit import directives of a compilation unit in source order.
    /// </summary>
    public static IReadOnlyList<ModuleImportInfo> GetImports(CompilationUnit unit)
    {
        var imports = new List<ModuleImportInfo>();
        foreach (var statement in unit.Declarations.Children.OfType<ImportStatement>())
        {
            var path = ModuleNames.PathOf(statement.Expression);
            if (path.Length == 0)
                continue;

            var pathSpan = statement.Expression.Span is { } p
                ? new SourceSpan(unit.Document.Name, p.Start, p.End)
                : null;
            var statementSpan = statement.Span is { } s
                ? new SourceSpan(unit.Document.Name, s.Start, s.End)
                : null;

            imports.Add(new ModuleImportInfo(path, statement.Wildcard, statement, unit, pathSpan, statementSpan));
        }

        return imports;
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="module"/> equals <paramref name="prefix"/> or sits under it
    /// on a dot-segment boundary (so <c>Math</c> matches <c>Math</c> and <c>Math.Vec</c>, never <c>Mathematics</c>).
    /// </summary>
    public static bool MatchesExactOrPrefix(string module, string prefix)
    {
        if (string.IsNullOrEmpty(module) || string.IsNullOrEmpty(prefix))
            return false;

        if (string.Equals(module, prefix, StringComparison.Ordinal))
            return true;

        return module.Length > prefix.Length
               && module[prefix.Length] == '.'
               && module.StartsWith(prefix, StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns <see langword="true"/> when an import directive covers <paramref name="module"/> according to
    /// compiler resolution rules (exact match, or dot-segment prefix match when wildcard).
    /// </summary>
    public static bool ImportCovers(string importPath, bool wildcard, string? module) =>
        ModuleNames.Covers((importPath, wildcard), module);

    /// <summary>
    /// Builds a map from explicitly declared module name to its unique declaring document path.
    /// Documents without an explicit <c>module</c> declaration are excluded (never derived from filenames).
    /// Modules declared by more than one distinct document are omitted as ambiguous.
    /// </summary>
    public static Dictionary<string, string> UniqueModuleTargets(IEnumerable<CompilationUnit> units)
    {
        var pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        var documentsOf = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var unit in units)
        {
            var module = ModuleNames.Of(unit);
            if (string.IsNullOrEmpty(module))
                continue;

            if (!documentsOf.TryGetValue(module, out var documents))
                documentsOf[module] = documents = new HashSet<string>(pathComparer);

            documents.Add(unit.Document.Name);
            targets[module] = unit.Document.Name;
        }

        foreach (var (module, documents) in documentsOf)
        {
            if (documents.Count != 1)
                targets.Remove(module);
        }

        return targets;
    }

    /// <summary>
    /// Resolves all compilation units in <paramref name="units"/> whose explicitly declared module matches
    /// <paramref name="importPath"/> (or sits beneath it on a dot-segment boundary when <paramref name="wildcard"/> is true).
    /// </summary>
    public static IReadOnlyList<CompilationUnit> ResolveImportTargets(
        string importPath,
        bool wildcard,
        IEnumerable<CompilationUnit> units)
    {
        if (string.IsNullOrEmpty(importPath))
            return [];

        var matches = new List<CompilationUnit>();
        foreach (var unit in units)
        {
            var module = ModuleNames.Of(unit);
            if (module is not null && ImportCovers(importPath, wildcard, module))
                matches.Add(unit);
        }

        return matches;
    }

    /// <summary>
    /// Resolves the single unambiguous compilation unit declaring <paramref name="importPath"/>.
    /// Returns <see langword="null"/> for wildcard imports, unknown modules, or modules declared by multiple documents.
    /// </summary>
    public static CompilationUnit? ResolveUniqueImportTarget(
        string importPath,
        bool wildcard,
        IEnumerable<CompilationUnit> units)
    {
        if (wildcard || string.IsNullOrEmpty(importPath))
            return null;

        var pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        CompilationUnit? match = null;
        var seen = new HashSet<string>(pathComparer);

        foreach (var unit in units)
        {
            var module = ModuleNames.Of(unit);
            if (!string.Equals(module, importPath, StringComparison.Ordinal))
                continue;

            seen.Add(unit.Document.Name);
            if (seen.Count > 1)
                return null;

            match = unit;
        }

        return match;
    }
}
