using Socordia.CodeAnalysis;
using Socordia.CodeAnalysis.AST;
using Socordia.Semantics;
using Socordia.Semantics.Symbols;
using Xunit;

namespace CompilerCompatibility.Tests;

// The symbols in scope at the source of a query: a parameter of a sequence type is one, and the model decides which types
// are sequences.
public class QuerySourceSymbolsTests
{
    [Fact]
    public void SymbolsInScope_ContainTheArrayParameter_AtTheSource()
    {
        const string source = "func run(values: i32[]) {\n    let r = from x in ";
        var unit = CompilationUnit.FromText(source);
        var model = new SemanticCompilation([unit]).GetModel(unit);

        var names = model.GetSymbolsInScope(source.Length).Select(symbol => symbol.Name).ToList();

        Assert.Contains("values", names);
    }
}
