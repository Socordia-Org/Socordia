using Microsoft.VisualStudio.TestTools.UnitTesting;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.Parsing;

namespace TestProject1;

// Helpers for the current parser API. A source is parsed into a CompilationUnit whose
// Declarations hold the top-level AST nodes. Tests read `nodes` and `errors`.
public class ParserTestBase
{
    protected static (IReadOnlyList<AstNode> nodes, List<Message> errors) ParseAndGetNodes(string source)
    {
        var unit = CompilationUnit.FromText(source);

        Assert.IsNotNull(unit.Declarations);

        return (unit.Declarations.Children, unit.Messages);
    }

    // Single-node form: `nodes` is the first top-level node.
    protected static (AstNode nodes, List<Message> errors) ParseAndGetNode(string source)
    {
        var (nodes, errors) = ParseAndGetNodes(source);

        return (nodes.First(), errors);
    }

    protected static (AstNode nodes, List<Message> errors) ParseAndGetNodesInFunction(string source)
    {
        return ParseAndGetNode(source);
    }
}