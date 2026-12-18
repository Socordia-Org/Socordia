using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.Parsing;
using Xunit;

namespace CompilerCompatibility.Tests;

// `$fields { … }` in the body of a mixin is read as a loop node that holds its statements, so the graph of the member
// can keep it. A loop whose body does not read as statements is skipped as before.
public class FieldLoopParsingTests
{
    private static readonly string MixinDirectory = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins"));

    private static IEnumerable<MemberLoop> LoopsOf(AstNode node)
    {
        if (node is MemberLoop loop)
            yield return loop;

        foreach (var child in node.Children)
        {
            foreach (var inner in LoopsOf(child))
                yield return inner;
        }
    }

    [Fact]
    public void StatementLoop_IsReadWithItsStatements()
    {
        var unit = CompilationUnit.FromText("loop.scs", """
            mixin Sum for class
            {
                implement SELF
                {
                    func Total() -> i32
                    {
                        let mut total: i32 = 0;
                        $fields { total = total + $field; }
                        return total;
                    }
                }
            }
            """);

        Assert.Empty(unit.Messages);

        var loop = Assert.Single(LoopsOf(unit.Declarations));

        Assert.Equal(MixinMemberKindName.Field, loop.Kind);
        Assert.Equal(string.Empty, loop.Separator);
        Assert.Single(loop.Children);
    }

    [Fact]
    public void ExpressionLoop_IsReadWithItsOperatorSeparatorAndBody()
    {
        var unit = CompilationUnit.FromText("loop.scs", """
            mixin Texts for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        return "SELF(" + $fields(' + ", " + ') { $field } + ")";
                    }
                }
            }
            """);

        Assert.Empty(unit.Messages);

        var loop = Assert.Single(Flatten(unit.Declarations).OfType<Socordia.CodeAnalysis.AST.Expressions.MemberLoopExpression>());

        Assert.Equal(MixinMemberKindName.Field, loop.Kind);
        Assert.Equal("+", loop.Operator);
        Assert.Equal(", ", loop.Separator);
        Assert.Equal("field", Assert.IsType<Socordia.CodeAnalysis.AST.Expressions.Placeholder>(loop.Body).Name.Name);
    }

    // A separator that is no operator, a string and the same operator stays a skipped placeholder.
    [Fact]
    public void ExpressionLoop_WithAnotherSeparator_IsSkipped()
    {
        var unit = CompilationUnit.FromText("loop.scs", """
            mixin Texts for class
            {
                implement SELF
                {
                    func Text() -> string
                    {
                        return $fields(", ") { $field };
                    }
                }
            }
            """);

        Assert.Empty(unit.Messages);
        Assert.Empty(Flatten(unit.Declarations).OfType<Socordia.CodeAnalysis.AST.Expressions.MemberLoopExpression>());
    }

    private static IEnumerable<AstNode> Flatten(AstNode node) =>
        new[] { node }.Concat(node.Children.SelectMany(Flatten));

    // Both `Deconstruct` loops hold a `$` in the middle of a name, which does not read as a statement or a parameter,
    // so the parser leaves them as empty nodes.
    [Fact]
    public void BaseMixins_ParseWithoutMessages()
    {
        foreach (var path in Directory.GetFiles(MixinDirectory, "*.scs"))
        {
            var unit = CompilationUnit.FromText(path, File.ReadAllText(path));

            Assert.True(unit.Messages.Count == 0, $"{Path.GetFileName(path)}: {string.Join("; ", unit.Messages)}");
        }
    }

    [Fact]
    public void StatementLoops_AreFoundInTheBaseMixinsThatUseThem()
    {
        var counts = Directory.GetFiles(MixinDirectory, "*.scs")
            .ToDictionary(Path.GetFileName, path => LoopsOf(CompilationUnit
                .FromText(path, File.ReadAllText(path)).Declarations).Count());

        Assert.Equal(3, counts["Aggregates.scs"]);
        Assert.Equal(4, counts["Arithmetic.scs"]);
        Assert.Equal(1, counts["Equality.scs"]);
        Assert.Equal(1, counts["Hashing.scs"]);
    }
}
