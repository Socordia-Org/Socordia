using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace TestProject1;

[TestClass]
public class SpanAuditTests
{
    private const string Sample = """
        module Demo;
        import System.Collections.Generic;

        enum Color { Red, Green }

        interface IShape { func Area() -> f64; }

        class Box<T> : IShape {
            let Value: T;
            prop Size: i32 { get; set; }
            constructor(value: T) { self.Value = value; }
            func Area() -> f64 { return 1.0; }
        }

        struct Point { let X: i32; }

        func Main(count: i32) -> i32 {
            let total = 0;
            let mut flag: bool = true;
            for i in 0..count {
                total = total + i * 2;
            }
            while (total > 10) { total = total - 1; }
            if (total == 3) { return total; } else { total = 4; }
            let box = Box<i32>::new(5);
            let area = box.Area();
            let p = Point { X: 1 };
            return total as i32;
        }
        """;

    private const string Broader = """
        union Shape(Circle, Square);
        unit m of f64;
        unit_group length of f64 { mm, m }
        bitfield Flags { Read = 1, Write = 2 }
        using Count = i32;
        mixin Named for class {
            prop Label: string { get { return "x"; } }
        }
        class Holder includes Named {
            prop Size: i32 { get; set; }
            func self(index: i32) -> i32 { get { return index; } }
        }
        macro twice(x: i32) { <[ $x + $x; ]>; }
        func Use(n: i32) -> i32 {
            let v = #twice(n);
            let (a, b) = (1, 2);
            let arr = [1, 2, 3];
            let t = arr[0];
            return v;
        }
        """;

    [TestMethod]
    public void BroaderConstructs_SpansStayInsideTheDocument()
    {
        var unit = CompilationUnit.FromText("broader.scs", Broader);
        var length = unit.Document.Text.ToString().Length;
        var problems = new List<string>();

        foreach (var node in Walk(unit.Declarations))
        {
            if (node.Span is { } span && (span.Start < 0 || span.End > length || span.Start > span.End))
                problems.Add($"{Describe(node)} span {span} outside document (length {length})");
        }

        Check(unit.Declarations, problems);

        Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
    }

    [TestMethod]
    public void BroaderConstructs_IdentifierSpansSpellTheirName()
    {
        var unit = CompilationUnit.FromText("broader.scs", Broader);
        var text = unit.Document.Text.ToString();
        var problems = new List<string>();

        foreach (var identifier in Walk(unit.Declarations).OfType<Identifier>())
        {
            if (identifier.Span is not { } span)
            {
                if (text.Contains(identifier.Name, StringComparison.Ordinal))
                    problems.Add($"Identifier '{identifier.Name}' has no span although its name is in the source");
                continue;
            }

            var actual = text[span.Start..span.End];
            if (actual != identifier.Name)
                problems.Add($"Identifier '{identifier.Name}' spans '{actual}' at {span}");
        }

        Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
    }

    [TestMethod]
    public void EverySpan_LiesInsideTheDocument_AndIsOrdered()
    {
        var unit = CompilationUnit.FromText("audit.scs", Sample);
        var length = unit.Document.Text.ToString().Length;
        var problems = new List<string>();

        foreach (var node in Walk(unit.Declarations))
        {
            if (node.Span is not { } span)
                continue;

            if (span.Start < 0 || span.End > length || span.Start > span.End)
                problems.Add($"{Describe(node)} span {span} outside document (length {length})");
        }

        Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
    }

    [TestMethod]
    public void Identifiers_SpanTextMatchesName()
    {
        var unit = CompilationUnit.FromText("audit.scs", Sample);
        var text = unit.Document.Text.ToString();
        var problems = new List<string>();

        foreach (var identifier in Walk(unit.Declarations).OfType<Identifier>())
        {
            // Synthesized names such as `.ctor`, `set_X` and `Finalize` have no source text, so they carry no span.
            if (identifier.Span is not { } span)
            {
                if (text.Contains(identifier.Name, StringComparison.Ordinal))
                    problems.Add($"Identifier '{identifier.Name}' has no span although its name is in the source");
                continue;
            }

            var actual = text[span.Start..span.End];
            if (actual != identifier.Name)
                problems.Add($"Identifier '{identifier.Name}' spans '{actual}' at {span}");
        }

        Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
    }

    [TestMethod]
    public void Declarations_SpanStartsWithTheirKeywordOrName()
    {
        var unit = CompilationUnit.FromText("audit.scs", Sample);
        var text = unit.Document.Text.ToString();
        var problems = new List<string>();

        foreach (var declaration in Walk(unit.Declarations).OfType<Declaration>())
        {
            // The span of a property accessor covers `get` or `set`; the name belongs to the property.
            if (declaration.Span is not { } span || (declaration.HasParent && declaration.Parent is PropertyDeclaration))
                continue;

            var name = DeclarationName(declaration);
            if (name is null || name.StartsWith('.'))
                continue;

            // A constructor's span starts at its keyword, so the name is not expected in the slice.
            var slice = text[span.Start..span.End];
            if (declaration is ConstructorDefinition)
                continue;

            if (!slice.Contains(name, StringComparison.Ordinal))
                problems.Add($"{declaration.GetType().Name} '{name}' span '{Trim(slice)}' does not contain its name");
        }

        Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
    }

    [TestMethod]
    public void ChildSpans_LieInsideTheirParent()
    {
        var unit = CompilationUnit.FromText("audit.scs", Sample);
        var problems = new List<string>();

        Check(unit.Declarations, problems);

        Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
    }

    private static void Check(AstNode parent, List<string> problems)
    {
        foreach (var child in parent.Children)
        {
            if (child is null)
                continue;

            if (child.Span is { } childSpan && parent.Span is { } parentSpan
                && (childSpan.Start < parentSpan.Start || childSpan.End > parentSpan.End))
            {
                problems.Add($"{Describe(child)} span {childSpan} leaves its parent {Describe(parent)} {parentSpan}");
            }

            Check(child, problems);
        }
    }

    private static IEnumerable<AstNode> Walk(AstNode node)
    {
        foreach (var child in node.Children)
        {
            if (child is null)
                continue;

            yield return child;

            foreach (var descendant in Walk(child))
                yield return descendant;
        }
    }

    private static string? DeclarationName(Declaration declaration) => declaration switch
    {
        ClassDeclaration c => c.Name,
        EnumDeclaration e => e.Name,
        UnionDeclaration u => u.Name,
        VariableStatement v => v.Name,
        FunctionDefinition f => f.Signature.Name.Name,
        _ => null
    };

    private static string Describe(AstNode node) => node switch
    {
        Identifier i => $"Identifier '{i.Name}'",
        _ => node.GetType().Name
    };

    private static string Trim(string text) => text.Length > 40 ? text[..40] + "…" : text;
}
