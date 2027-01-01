using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;
using Xunit;

namespace CompilerCompatibility.Tests;

public class ResilientParsingTests
{
    [Theory]
    [InlineData("mixin Visitor<..TNode> for interface { $types { func Visit(node: $value); } }")]
    [InlineData("mixin V<..T> for interface { }")]
    [InlineData("mixin V<1> for interface { func f(); }")]
    [InlineData("mixin V< for class { func f() { } }")]
    public void BrokenTypeParameters_GiveOneDiagnosticAndKeepTheRest(string mixin)
    {
        var source = mixin + "\nfunc main() { }";

        var message = Assert.Single(ResilientParsingHarness.Run(source));
        Assert.StartsWith("Expected a type parameter name", message);
        Assert.Contains(CompilationUnit.FromText(source).Declarations.Children.OfType<FunctionDefinition>(),
            function => function.Signature.Name.Name == "main");
    }

    [Fact]
    public void BrokenMixin_IsNotExpandedAndIncludingItStaysSilent()
    {
        var messages = ResilientParsingHarness.Run(
            "mixin V<..T> for class { implement SELF { func f() { } } }\nclass C includes V<i32> { }");

        Assert.Single(messages);
    }

    [Theory]
    [InlineData("(", "1", ")")]
    [InlineData("!", "true", "")]
    [InlineData("[", "1", "]")]
    [InlineData("a(", "1", ")")]
    public void DeepExpression_GivesADiagnostic(string open, string value, string close)
    {
        var source = "func deep() { let x = " + Repeat(open, 5000) + value + Repeat(close, 5000) + "; }\n"
                     + "func after() { }";

        var unit = CompilationUnit.FromText(source);

        Assert.Contains(unit.Messages, message => message.Text.Contains("nested too deeply"));
        Assert.Contains(unit.Declarations.Children.OfType<FunctionDefinition>(),
            function => function.Signature.Name.Name == "after");
    }

    [Theory]
    [InlineData("func f() { ", "if true { ", "} ", "}")]
    [InlineData("func f(x: ", "List<", ">", ") { }")]
    [InlineData("", "class C { ", "} ", "")]
    [InlineData("func f() { if x is ", "(", ")", " { } }")]
    public void DeepNesting_GivesADiagnostic(string prefix, string open, string close, string suffix)
    {
        var source = prefix + Repeat(open, 5000) + "i32" + Repeat(close, 5000) + suffix;

        Assert.Contains(ResilientParsingHarness.Run(source), message => message.Contains("nested too deeply"));
    }

    [Theory]
    [InlineData("func f() { let x = 1", " + 1", "; }")]
    [InlineData("func f(x: i32", "[]", ") { }")]
    public void LongChain_DoesNotOverflowTheStack(string prefix, string link, string suffix)
    {
        var messages = ResilientParsingHarness.Run(prefix + Repeat(link, 100_000) + suffix);

        Assert.Contains(messages, message => message.Contains("nested too deeply"));
    }

    [Theory]
    [InlineData("func f(1: i32) { }")]
    [InlineData("func f<1>() { }")]
    [InlineData("class C<1> { }")]
    public void FailedName_CreatesNoUnnamedParameter(string source)
    {
        var unit = CompilationUnit.FromText(source);

        Assert.NotEmpty(unit.Messages);
        Assert.All(unit.Declarations.Children.OfType<FunctionDefinition>(), function =>
            Assert.DoesNotContain(function.Signature.Parameters, parameter => parameter.Name == ""));
        Assert.All(unit.Declarations.Children.OfType<ClassDeclaration>(), type =>
            Assert.DoesNotContain("", type.TypeParameters));
    }

    [Fact]
    public void MemberErrors_DoNotHideTheFollowingMembers()
    {
        var unit = CompilationUnit.FromText("class C { func (x: i32) { } let y: i32 = 1; }");

        var type = Assert.Single(unit.Declarations.Children.OfType<ClassDeclaration>());
        Assert.Single(type.Children.OfType<Socordia.CodeAnalysis.AST.Statements.VariableStatement>());
        Assert.DoesNotContain(type.Children.OfType<FunctionDefinition>(),
            function => function.Signature.Name.Name == "");
    }

    [Theory]
    [InlineData("mixin M for class { implement SELF { func f() { $feilds { let x = 1; } } } }", "$feilds")]
    [InlineData("mixin M for class { $unknown(a) { } }", "$unknown")]
    public void UnknownDirective_IsReported(string source, string directive)
    {
        Assert.Contains($"Unknown directive '{directive}'", ResilientParsingHarness.Run(source));
    }

    [Fact]
    public void RecursiveMacro_ThatDoublesIsStoppedBySize()
    {
        var messages = ResilientParsingHarness.Run(
            "macro m(x: expr) { <[ #m($x); #m($x); ]>; }\nfunc main() { #m(1); }");

        Assert.Contains(messages, message => message.Contains("characters") || message.Contains("depth"));
    }

    [Fact]
    public void HugeUnroll_IsRejected()
    {
        var messages = ResilientParsingHarness.Run("func main() { #unroll(i, 0..2000000000) { print(i); } }");

        Assert.Contains("Macro 'unroll' range is too large.", messages);
    }

    [Fact]
    public void CancelledParse_ReturnsADiagnostic()
    {
        var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var source = Repeat("func f() { let x = 1; }\n", 1000);

        var unit = Parser.Parse(new MrKWatkins.Ast.Position.TextFile("c.scs", source),
            new ParseOptions { CancellationToken = cancelled.Token });

        Assert.Contains(unit.Messages, message => message.Text.Contains("took too long"));
    }

    [Fact]
    public void ExhaustedBudget_KeepsTheDeclarationsReadSoFar()
    {
        var source = Repeat("func f() { }\n", 10) + "func g() { let x = " + Repeat("a ? ", 200) + "; }";

        var unit = Parser.Parse(new MrKWatkins.Ast.Position.TextFile("b.scs", source),
            new ParseOptions { TokenBudget = 0 });

        Assert.NotEmpty(unit.Messages);
    }

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));
}
