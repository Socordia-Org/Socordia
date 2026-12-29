using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Xunit;

namespace CompilerCompatibility.Tests;

// An import without a complete path has no expression to build, so the parser skips it instead of failing. Completion
// in the editor parses the document while it is still being typed, so this must not throw.
public class ImportParsingTests
{
    private static IEnumerable<ImportStatement> ImportsOf(AstNode node)
    {
        if (node is ImportStatement import)
            yield return import;

        foreach (var child in node.Children)
        {
            foreach (var inner in ImportsOf(child))
                yield return inner;
        }
    }

    [Fact]
    public void IncompleteImport_DoesNotThrow()
    {
        var unit = CompilationUnit.FromText("incomplete.scs", """
            import
            func main() { }
            """);

        Assert.Empty(ImportsOf(unit.Declarations));
    }

    [Fact]
    public void CompleteImport_IsStillRead()
    {
        var unit = CompilationUnit.FromText("complete.scs", """
            import System.Text;
            func main() { }
            """);

        var import = Assert.Single(ImportsOf(unit.Declarations));

        Assert.False(import.Wildcard);
    }
}
