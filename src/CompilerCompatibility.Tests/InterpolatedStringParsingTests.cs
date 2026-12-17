using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Xunit;

namespace CompilerCompatibility.Tests;

// An interpolated string is a literal with at least one hole. A string without a hole stays a plain literal.
public class InterpolatedStringParsingTests
{
    [Fact]
    public void StringWithoutHole_StaysAPlainLiteral()
    {
        var unit = CompilationUnit.FromText("plain.scs", "func Use() { let s = \"hello\"; }");

        Assert.Empty(unit.Messages);
        Assert.Empty(Interpolated(unit));
    }

    [Fact]
    public void DollarName_BecomesAHole()
    {
        var unit = CompilationUnit.FromText("name.scs", "func greet(msg: string) { let s = \"hello $msg\"; }");

        Assert.Empty(unit.Messages);
        var interpolated = Assert.Single(Interpolated(unit));
        Assert.Equal(2, interpolated.Parts.Count);
        Assert.Equal("hello ", Assert.IsType<InterpolatedStringText>(interpolated.Parts[0]).Text);
        var hole = Assert.IsType<InterpolatedStringHole>(interpolated.Parts[1]);
        Assert.Equal("msg", Assert.IsType<Identifier>(hole.Value).Name);
    }

    [Fact]
    public void BracedExpression_KeepsTheOperatorsInsideTheHole()
    {
        var unit = CompilationUnit.FromText("sum.scs", "func Use(a: i32, b: i32) { let s = \"sum: ${a + b}\"; }");

        Assert.Empty(unit.Messages);
        var hole = Assert.IsType<InterpolatedStringHole>(Assert.Single(Interpolated(unit)).Parts[1]);
        Assert.IsType<BinaryOperatorExpression>(hole.Value);
    }

    [Fact]
    public void AlignmentAndFormat_AreSplitFromTheExpression()
    {
        var unit = CompilationUnit.FromText("format.scs",
            "func Use(x: f64) { let s = \"total: ${x,8:F2}\"; }");

        Assert.Empty(unit.Messages);
        var hole = Assert.IsType<InterpolatedStringHole>(Assert.Single(Interpolated(unit)).Parts[1]);
        Assert.IsType<Identifier>(hole.Value);
        Assert.NotNull(hole.Alignment);
        Assert.Equal("F2", hole.Format);
    }

    [Fact]
    public void EscapedDollar_IsLiteralText()
    {
        var unit = CompilationUnit.FromText("escape.scs", "func Use() { let s = \"costs \\$5\"; }");

        Assert.Empty(unit.Messages);
        Assert.Empty(Interpolated(unit));
    }

    [Fact]
    public void DollarBeforeADigit_IsLiteralText()
    {
        var unit = CompilationUnit.FromText("digit.scs", "func Use() { let s = \"5$ and $ 5\"; }");

        Assert.Empty(unit.Messages);
        Assert.Empty(Interpolated(unit));
    }

    [Fact]
    public void QuotesInsideAHole_DoNotEndTheString()
    {
        var unit = CompilationUnit.FromText("quotes.scs", "func Use() { let s = \"a ${f(\"x\")} b\"; }");

        Assert.Empty(unit.Messages);
        Assert.Single(Interpolated(unit));
    }

    [Fact]
    public void UnterminatedHole_IsReported()
    {
        var unit = CompilationUnit.FromText("open.scs", "func Use(a: i32) { let s = \"sum: ${a\"; }");

        Assert.NotEmpty(unit.Messages);
    }

    private static List<InterpolatedStringExpression> Interpolated(CompilationUnit unit) =>
        Descendants(unit.Declarations).OfType<InterpolatedStringExpression>().ToList();

    private static IEnumerable<AstNode> Descendants(AstNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }
}
