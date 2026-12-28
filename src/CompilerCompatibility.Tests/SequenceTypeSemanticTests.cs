using Socordia.CodeAnalysis;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.Semantics;
using Socordia.Semantics.Symbols;
using Xunit;

namespace CompilerCompatibility.Tests;

// A type is a sequence a query can read when it has the Where and Select methods, or is one of the known sequence types.
public class SequenceTypeSemanticTests
{
    private static SemanticModel ModelOf(string source, out CompilationUnit unit)
    {
        unit = CompilationUnit.FromText(source);
        return new SemanticCompilation([unit]).GetModel(unit);
    }

    // The type of the initializer of the first variable in the document.
    private static TypeSymbol? TypeOfFirstInitializer(SemanticModel model, CompilationUnit unit)
    {
        var variable = AstTraversal.Descendants(unit.Declarations).OfType<VariableStatement>().First();
        return model.GetTypeInfo(variable.Initializer!).Type;
    }

    [Fact]
    public void Array_IsASequence()
    {
        var model = ModelOf("func main(values: i32[]) { let copy = values; }", out var unit);

        Assert.True(model.IsSequenceType(TypeOfFirstInitializer(model, unit)));
    }

    [Fact]
    public void Type_WithWhereAndSelect_IsASequence()
    {
        var model = ModelOf("class Bag { func Where(keep: i32) -> Bag { return self; } " +
                            "func Select(map: i32) -> Bag { return self; } }\n" +
                            "func main(bag: Bag) { let copy = bag; }", out var unit);

        Assert.True(model.IsSequenceType(TypeOfFirstInitializer(model, unit)));
    }

    [Fact]
    public void Type_WithoutWhereAndSelect_IsNotASequence()
    {
        var model = ModelOf("class Box { let Value: i32; }\nfunc main(box: Box) { let copy = box; }", out var unit);

        Assert.False(model.IsSequenceType(TypeOfFirstInitializer(model, unit)));
    }

    [Fact]
    public void Null_IsNotASequence()
    {
        var model = ModelOf("func main() { }", out _);

        Assert.False(model.IsSequenceType(null));
    }
}
