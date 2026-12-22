using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.LSP.Core;
using Xunit;

namespace CompilerCompatibility.Tests;

// `import System.Text.*;` brings the namespaces below the path in as well, so a document reaches a type of
// `System.Text.RegularExpressions` without naming that namespace too.
public class ImportTests
{
    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);

        return path;
    }

    // The library declares its type and its free function in a namespace below the imported path.
    private static string Library() => CompilerRunner.CompileWith(
        [Source("""
            public struct Widget
            {
                let Value: i32;
            }

            func answer() -> i32
            {
                return 42;
            }
            """)],
        "--root-namespace", "Lib.Sub.Deep", "--output-type", "Library");

    private static string Program(string imports) => Source($$"""
        import {{imports}}

        func use(widget: Widget) -> i32
        {
            return widget.Value;
        }

        func callAnswer() -> i32
        {
            return answer();
        }

        func main() { }
        """);

    // The star stands for the namespaces below `Lib.Sub`, so the type and the function of `Lib.Sub.Deep` are found.
    [Fact]
    public void WildcardImport_ReachesTheNamespacesBelow()
    {
        var library = Library();
        var program = Program("Lib.Sub.*;");

        var dll = CompilerRunner.CompileWith([program], "--reference", library, "--root-namespace", "WildcardOut");

        Assert.True(File.Exists(dll));
    }

    // The compiler reaches the imports of a tree through the shared module-name rule; the unit and its declarations
    // read the same paths.
    [Fact]
    public void ImportPaths_FollowTheSharedModuleNameRule()
    {
        var unit = CompilationUnit.FromFile(Source("import Lib.Sub;\nimport Lib.Deep.*;\n"));

        Assert.Equal([("Lib.Sub", false), ("Lib.Deep", true)], ModuleNames.ImportPathsOf(unit).ToList());
        Assert.Equal(ModuleNames.ImportPathsOf(unit).ToList(), ModuleNames.ImportPathsOf(unit.Declarations).ToList());
    }

    // The compiler reads the module of a document through the same rule as the language server, whether it holds the
    // unit or only its declarations.
    [Fact]
    public void ModuleName_FollowsTheSharedModuleNameRule()
    {
        var unit = CompilationUnit.FromFile(Source("module Lib.Sub;\n\nfunc main() { let value = 1<cm>; }\n"));
        var literal = Assert.Single(Descendants(unit.Declarations).OfType<UnitLiteral>());

        Assert.Equal("Lib.Sub", ModuleNames.Of(unit));
        Assert.Equal(ModuleNames.Of(unit), ModuleNames.Of(unit.Declarations));
        Assert.Equal("Lib.Sub", ModuleNames.Of(literal));
    }

    private static IEnumerable<AstNode> Descendants(AstNode node) =>
        node.Children.SelectMany(child => Descendants(child).Prepend(child));

    // Without the star only the namespace itself is imported, and nothing of `Lib.Sub.Deep` is visible.
    [Fact]
    public void PlainImport_DoesNotReachTheNamespacesBelow()
    {
        var library = Library();
        var program = Program("Lib.Sub;");

        var error = Assert.ThrowsAny<Exception>(() =>
            CompilerRunner.CompileWith([program], "--reference", library, "--root-namespace", "PlainOut"));

        Assert.Contains("Type 'Widget' not found", error.Message);
    }
}
