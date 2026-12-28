using Socordia.CodeAnalysis;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Literals;
using Socordia.Semantics;
using Xunit;

namespace CompilerCompatibility.Tests;

// The semantic model shows a named tuple with its element names, and types `tuple.name` as that element.
public class NamedTupleSemanticTests
{
    private static SemanticModel ModelOf(string source, out CompilationUnit unit)
    {
        unit = CompilationUnit.FromText(source);
        return new SemanticCompilation([unit]).GetModel(unit);
    }

    [Fact]
    public void NamedTupleLiteral_TypeKeepsItsElementNames()
    {
        var model = ModelOf("func main() { let point = (x: 1, y: 2); }", out var unit);

        var literal = AstTraversal.Descendants(unit.Declarations).OfType<TupleLiteral>().Single();

        Assert.Equal("(x: i32, y: i32)", model.GetTypeInfo(literal).Type?.Display);
    }

    [Fact]
    public void MemberOfNamedTuple_IsTypedAsThatElement()
    {
        var model = ModelOf("func main() { let point = (x: 1, y: 2); let sum = point.y; }", out var unit);

        var access = AstTraversal.Descendants(unit.Declarations)
            .OfType<Socordia.CodeAnalysis.AST.Expressions.BinaryOperatorExpression>()
            .Single(binary => binary.Operator == ".");

        Assert.Equal("i32", model.GetTypeInfo(access).Type?.Display);
    }
}
