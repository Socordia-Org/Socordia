using Attribute = Socordia.CodeAnalysis.AST.Attribute;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.CodeAnalysis.Parsing;
using Socordia.CodeAnalysis.Validation;
using SocordiaC.Analysis;
using Xunit;

namespace CompilerCompatibility.Tests;

// `@SuppressMessage(category, id, Justification = "...")` hides a finding of that id inside the declaration it is written on.
public class SuppressMessageTests
{
    // A declaration whose span is the given range, carrying a SuppressMessage attribute with the given id and reason.
    private static ClassDeclaration Declared((int Start, int End) span, string id, string? justification)
    {
        var declaration = new ClassDeclaration("Legacy", null, [], []);
        declaration.Span = span;
        declaration.Attributes.Add(Attribute(id, justification));
        return declaration;
    }

    // `@SuppressMessage("SOC", id, Justification = "...")`: two positional strings and a named argument, which the parser
    // reads as an assignment.
    private static Attribute Attribute(string id, string? justification)
    {
        var children = new List<AstNode> { new LiteralNode("SOC"), new LiteralNode(id) };
        if (justification is not null)
        {
            children.Add(new BinaryOperatorExpression("=", new Identifier("Justification"), new LiteralNode(justification)));
        }

        return new Attribute(new SimpleTypeName("SuppressMessage"), children);
    }

    [Fact]
    public void MatchingId_InsideTheDeclaration_IsSuppressed()
    {
        var declaration = Declared((0, 100), "SOC021", "Generated code");

        Assert.True(SuppressionFilter.IsSuppressed([declaration], "SOC021", (10, 20)));
    }

    [Fact]
    public void Finding_OutsideTheDeclaration_IsNotSuppressed()
    {
        var declaration = Declared((0, 100), "SOC021", "Generated code");

        Assert.False(SuppressionFilter.IsSuppressed([declaration], "SOC021", (150, 160)));
    }

    [Fact]
    public void OtherId_IsNotSuppressed()
    {
        var declaration = Declared((0, 100), "SOC021", "Generated code");

        Assert.False(SuppressionFilter.IsSuppressed([declaration], "SOC022", (10, 20)));
    }

    // A suppression without a reason is ineffective, so an empty justification does not suppress.
    [Fact]
    public void EmptyJustification_DoesNotSuppress()
    {
        var declaration = Declared((0, 100), "SOC021", "");

        Assert.False(SuppressionFilter.IsSuppressed([declaration], "SOC021", (10, 20)));
    }

    // Without the named justification the attribute gives no reason, so it does not suppress either.
    [Fact]
    public void MissingJustification_DoesNotSuppress()
    {
        var declaration = Declared((0, 100), "SOC021", null);

        Assert.False(SuppressionFilter.IsSuppressed([declaration], "SOC021", (10, 20)));
    }

    // The analyzer runner used by the build and the LSP filters a finding through the declaration that carries the
    // attribute. `let value = 1;` is an unused local, reported as SOC005.
    [Theory]
    [InlineData("@SuppressMessage(\"SOC\", \"SOC005\", Justification = \"Generated code\")\n", false)]
    [InlineData("@SuppressMessage(\"SOC\", \"SOC005\", Justification = \"\")\n", true)]
    [InlineData("@SuppressMessage(\"SOC\", \"SOC005\")\n", true)]
    [InlineData("@SuppressMessage(\"SOC\", \"SOC021\", Justification = \"Generated code\")\n", true)]
    public void AnalyzerRunner_ReportsSoc005_OnlyWhenNotSuppressed(string attributeLine, bool reported)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"suppress-{Guid.NewGuid():N}.scs");
        var source = attributeLine +
            "func helper() -> i32\n" +
            "{\n" +
            "    let value = 1;\n" +
            "    return 2;\n" +
            "}\n";

        try
        {
            System.IO.File.WriteAllText(path, source);
            var unit = CompilationUnit.FromFile(path);
            var messages = AnalyzerRunner.Run([unit], []);
            var soc005 = messages.Where(message => message.Text.StartsWith("SOC005", StringComparison.Ordinal)).ToList();

            Assert.Equal(reported, soc005.Count > 0);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }
}
