using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;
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

        Assert.AreEqual(0, unit.Messages.Count, "Parsefehler: " + string.Join("; ", unit.Messages));

        var missing = Nodes(unit.Declarations)
            .OfType<Declaration>()
            .Where(node => node.Span is null)
            .Select(node => node.GetType().Name)
            .ToList();

        Assert.AreEqual(0, missing.Count, "Without a position: " + string.Join(", ", missing));
    }

    // Every node the parser builds from source knows its text, not only the declarations. An identifier inside an
    // expression used to have none, so the editor had to search the parent's span for the name.
    [TestMethod]
    public void EveryNodeKnowsWhereItStands()
    {
        var unit = CompilationUnit.FromText(Source);

        Assert.AreEqual(0, unit.Messages.Count, "Parsefehler: " + string.Join("; ", unit.Messages));

        var missing = Nodes(unit.Declarations)
            .Where(node => node.Span is null && node is not EmptyNode and not NoTypeName)
            .Select(node => $"{node.GetType().Name} in {node.Parent?.GetType().Name}")
            .Distinct()
            .OrderBy(name => name)
            .ToList();

        Assert.AreEqual(0, missing.Count, "Ohne Position: " + string.Join(", ", missing));
    }

    // The same over expressions: a call, a member, a cast, a generic and a destructuring declaration all carry the
    // text they were written as, down to the identifiers inside them.
    [TestMethod]
    public void EveryNodeOfAnExpressionKnowsWhereItStands()
    {
        const string source = """
            func use(values: i32[], box: Box, point: Point) -> i32 {
                let (x, y) = point;
                let first = values[0];
                let made = box.Get();
                let cast = y as i32;
                return made + cast + first;
            }
            """;

        var unit = CompilationUnit.FromText(source);

        Assert.AreEqual(0, unit.Messages.Count, "Parsefehler: " + string.Join("; ", unit.Messages));

        var missing = Nodes(unit.Declarations)
            .Where(node => node.Span is null && node is not EmptyNode and not NoTypeName)
            .Select(node => $"{node.GetType().Name} in {node.Parent?.GetType().Name}")
            .Distinct()
            .OrderBy(name => name)
            .ToList();

        Assert.AreEqual(0, missing.Count, "Ohne Position: " + string.Join(", ", missing));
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

    // The text of a call argument is what the caller wrote: a named argument's text starts after its `name:`.
    [TestMethod]
    public void CallArgumentsKeepTheTextTheCallerWrote()
    {
        const string source = "func test() { report(invoice_total, order.Total + 1, value: total > limit); }";
        var unit = CompilationUnit.FromText(source);

        var call = Nodes(unit.Declarations.Children[0]).OfType<CallExpression>().Single();
        var arguments = call.Arguments.ToList();

        Assert.AreEqual("invoice_total", arguments[0].SourceText);
        Assert.AreEqual("order.Total + 1", arguments[1].SourceText);
        Assert.AreEqual("total > limit", ((NamedArgument)arguments[2]).Value.SourceText);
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
