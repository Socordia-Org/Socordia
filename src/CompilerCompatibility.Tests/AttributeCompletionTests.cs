using MrKWatkins.Ast.Position;
using Socordia.CodeAnalysis.Parsing;
using Socordia.Semantics;
using Socordia.Semantics.Symbols;
using Xunit;

namespace CompilerCompatibility.Tests;

public class AttributeCompletionTests
{
    private const string Source = """
        enum Access { Read = 1, Write = 2 }

        let Limit: i32 = 10;
        let mut Counter: i32 = 0;

        @Permission(Access::Read)
        class Guarded {}
        """;

    private static IReadOnlyList<string> NamesAt(string marker)
    {
        var offset = Source.IndexOf(marker, StringComparison.Ordinal);
        var unit = Parser.Parse(new TextFile("doc", Source));
        var model = new SemanticCompilation([unit], []).GetModel(unit, [], offset);

        return model.GetSymbolsInScope(offset).Select(symbol => symbol.Name).ToList();
    }

    [Fact]
    public void InsideAnAttribute_OffersImmutableConstantsButNotMutableValues()
    {
        var names = NamesAt("Access::Read");

        Assert.Contains("Limit", names);
        Assert.DoesNotContain("Counter", names);
    }

    [Fact]
    public void OutsideAnAttribute_OffersTheMutableValueToo()
    {
        var names = NamesAt("class Guarded");

        Assert.Contains("Counter", names);
    }
}
