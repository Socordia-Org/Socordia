using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Xunit;

namespace CompilerCompatibility.Tests;

// A function body carries the span from its opening brace to its closing brace, so tools can tell which lines of the
// document belong to it.
public class FunctionBodySpanTests
{
    private static IEnumerable<FunctionDefinition> FunctionsOf(AstNode node)
    {
        if (node is FunctionDefinition function)
            yield return function;

        foreach (var child in node.Children)
        {
            foreach (var inner in FunctionsOf(child))
                yield return inner;
        }
    }

    [Fact]
    public void FunctionBody_SpanStartsAtOpeningBraceAndEndsAtClosingBrace()
    {
        const string text = "func main() {\n    print(\"hi\");\n}\n";
        var unit = CompilationUnit.FromText("body.scs", text);

        var function = Assert.Single(FunctionsOf(unit.Declarations));
        var span = Assert.NotNull(function.BodySpan);

        Assert.Equal('{', text[span.Start]);
        Assert.Equal('}', text[span.End - 1]);
    }
}
