using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;

namespace TestProject1.AST;

// Where a node stands in its document is what the editor uses to place hovers, jumps and renames. A node without a
// position makes the language server search the text for the name instead, and that search can land on the wrong
// occurrence - a parameter named `value` next to a type named `Value` is enough.
[TestClass]
public class SourceLocationTests : ParserTestBase
{
    private const string Source = """
        using int as i32;

        bitfield Flags { DivideByZero = 0, IsNull = 1 }

        enum Colors { White, Red = 1 }

        struct Point {
            let X : i32;
            let Y : i32;
        }

        class Shape {
            let Name : string;

            func Describe(prefix : string = "x") -> string {
                return prefix;
            }
        }

        func flow(something : i32, hello : bool = true) -> i32 {
            let count : i32 = 0;
            if count < 2 { count; } else { 1; }
            while count < 2 { count; }
            for x : i32 in 1..5 { x; }
            return count;
        }
        """;

    // Every declaration the parser builds from source knows the text it was written as. Synthesized nodes - the
    // placeholder for a missing initializer, the accessors a property generates - have no text of their own.
    [TestMethod]
    public void EveryDeclarationKnowsWhereItStands()
    {
        var unit = CompilationUnit.FromText(Source);

        var missing = Nodes(unit.Declarations)
            .OfType<Declaration>()
            .Where(node => node.Span is null)
            .Select(node => node.GetType().Name)
            .ToList();

        Assert.AreEqual(0, missing.Count, "Without a position: " + string.Join(", ", missing));
    }

    // A position is only useful when it covers the node's own text.
    [TestMethod]
    public void AParameterCoversItsOwnText()
    {
        const string source = "func test(something : i32, hello : bool = true) -> i32 { 123; }";
        var unit = CompilationUnit.FromText(source);
        var function = (FunctionDefinition)unit.Declarations.Children[0];

        var texts = function.Signature.Parameters
            .Select(parameter => TextOf(parameter, source))
            .ToList();

        CollectionAssert.AreEqual(new[] { "something : i32", "hello : bool = true" }, texts);
    }

    private static string? TextOf(AstNode node, string source) =>
        node.Span is { } span ? source[span.Start..span.End] : null;

    private static IEnumerable<AstNode> Nodes(AstNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;

            foreach (var nested in Nodes(child))
                yield return nested;
        }
    }
}
