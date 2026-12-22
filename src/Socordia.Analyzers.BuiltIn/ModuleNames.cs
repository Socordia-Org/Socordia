using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;

namespace Socordia.LSP.Core;

// The dotted name of the module a document declares, and the modules it imports.
public static class ModuleNames
{
    public static string? Of(CompilationUnit unit) => Of(unit.Declarations);

    // The same for the declarations of a document, for a caller that reaches a node without its unit (the compiler).
    public static string? Of(RootBlock declarations) =>
        declarations.Children.OfType<ModuleDeclaration>().FirstOrDefault()?.Canonicalize();

    // The module of a document a node belongs to, read from the root of its tree.
    public static string? Of(AstNode node) => RootOf(node) is { } root ? Of(root) : null;

    private static RootBlock? RootOf(AstNode node)
    {
        for (var current = node; current is not null; current = current.HasParent ? current.Parent : null)
        {
            if (current is RootBlock root)
                return root;
        }

        return null;
    }

    // The modules of the base library, imported into every compilation, so their units, rules, macros, mixins and
    // extension methods are available without an import statement. They only take effect when the base library is
    // referenced.
    public static readonly IReadOnlyList<string> DefaultImports =
        ["Socordia.Base", "Socordia.Base.Units", "Socordia.Base.Macros", "Socordia.Base.Mixins", "Socordia.Base.Extensions"];

    // The modules the document imports, in the order they are written and without duplicates. `System` and the
    // modules of the base library are imported implicitly, so their names are available without an import statement.
    public static IEnumerable<string> ImportsOf(CompilationUnit unit) =>
        AllImportPathsOf(unit).Select(import => import.Path).Distinct(StringComparer.Ordinal);

    // The namespaces the document can name a type or a function from. A wildcard import stands for the namespaces
    // below its path, which only the referenced libraries can tell.
    // The namespaces the libraries declare, read by the host (the language server or the compiler). The analyzers do not
    // index assemblies themselves, so the host sets this once; without it no library namespace is known.
    public static Func<IEnumerable<string>, IEnumerable<string>> KnownNamespacesOf { get; set; } = _ => [];

    public static IEnumerable<string> NamespacesOf(CompilationUnit unit, IEnumerable<string> assemblies) =>
        unit.Declarations.Children.OfType<ImportStatement>()
            .SelectMany(statement => Expand(PathOf(statement.Expression), statement.Wildcard, assemblies))
            .Concat(DefaultImports)
            .Append(ImplicitSystem)
            .Distinct(StringComparer.Ordinal);

    // The written imports with the star they may carry, plus the implicit System and default modules.
    public static IReadOnlyList<(string Path, bool Wildcard)> AllImportPathsOf(CompilationUnit unit) =>
    [
        .. ImportPathsOf(unit),
        .. DefaultImports.Select(module => (Path: module, Wildcard: false)),
        (Path: ImplicitSystem, Wildcard: false)
    ];

    // The imports of the document with the star they may carry.
    public static IReadOnlyList<(string Path, bool Wildcard)> ImportPathsOf(CompilationUnit unit) =>
        ImportPathsOf(unit.Declarations);

    // The same for the declarations of a document, for a caller that reaches a node without its unit (the compiler).
    public static IReadOnlyList<(string Path, bool Wildcard)> ImportPathsOf(RootBlock declarations) =>
        [.. declarations.Children.OfType<ImportStatement>()
            .Select(statement => (Path: PathOf(statement.Expression), statement.Wildcard))
            .Where(import => import.Path.Length > 0)];

    // The imports of the document a node belongs to, for a caller that only holds the node (the compiler).
    public static IReadOnlyList<(string Path, bool Wildcard)> ImportPathsOf(AstNode node) =>
        RootOf(node) is { } root ? ImportPathsOf(root) : [];

    // True when an import covers the module: its own path, and with a star every module below it.
    public static bool Covers((string Path, bool Wildcard) import, string? module)
    {
        if (module is null)
            return false;

        if (module == import.Path)
            return true;

        return import.Wildcard && module.StartsWith(import.Path + ".", StringComparison.Ordinal);
    }

    // The modules the document reaches through its imports: the paths themselves and, for a star, the modules the
    // open documents declare below them and - where the libraries are known - their namespaces too.
    public static IReadOnlySet<string> ImportedModules(CompilationUnit unit, IEnumerable<CompilationUnit> units,
        IEnumerable<string>? assemblies = null)
    {
        var openModules = units.Select(Of).OfType<string>().ToList();
        var known = assemblies is null ? [] : KnownNamespacesOf(assemblies).ToList();
        HashSet<string> modules = new(StringComparer.Ordinal);

        foreach (var import in ImportPathsOf(unit))
        {
            modules.Add(import.Path);

            if (!import.Wildcard)
                continue;

            foreach (var module in openModules.Concat(known))
            {
                if (Covers((import.Path, true), module))
                    modules.Add(module);
            }
        }

        foreach (var module in DefaultImports)
            modules.Add(module);

        modules.Add(ImplicitSystem);

        return modules;
    }

    // The namespaces an import stands for: its own path, and with a star every known namespace below it.
    public static IEnumerable<string> Expand((string Path, bool Wildcard) import, IEnumerable<string> knownNamespaces)
    {
        if (import.Path.Length == 0)
            return [];

        if (!import.Wildcard)
            return [import.Path];

        var below = knownNamespaces
            .Where(ns => ns.StartsWith(import.Path + ".", StringComparison.Ordinal));

        return [import.Path, .. below];
    }

    private static IEnumerable<string> Expand(string path, bool wildcard, IEnumerable<string> assemblies)
    {
        if (path.Length == 0)
            return [];

        if (!wildcard)
            return [path];

        return Expand((path, true), KnownNamespacesOf(assemblies));
    }

    public const string ImplicitSystem = "System";

    // Flattens the chain of identifiers the parser builds for a dotted name such as `Socordia.Base.Units`.
    public static string PathOf(AstNode node) => node switch
    {
        Identifier identifier => identifier.Name,
        BinaryOperatorExpression { Operator: "." } binary => Join(PathOf(binary.Left), PathOf(binary.Right)),
        _ => node.ToString() ?? string.Empty
    };

    private static string Join(string left, string right) =>
        left.Length == 0 ? right : right.Length == 0 ? left : $"{left}.{right}";
}
