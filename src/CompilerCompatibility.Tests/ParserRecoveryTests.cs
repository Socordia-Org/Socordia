using Socordia.CodeAnalysis.AST;
using Xunit;

namespace CompilerCompatibility.Tests;

// Incomplete input must end the parse, not let it round the end of the document: the iterator stops advancing at
// the last token, so a loop without a termination condition of its own would never finish.
public class ParserRecoveryTests
{
    [Theory]
    [InlineData("type Count = i32;")]
    [InlineData("type Shape = | Circle(radius: i32")]
    [InlineData("type Shape = | Circle(")]
    [InlineData("class Pipe {")]
    [InlineData("class Pipe { let X: List<i32")]
    [InlineData("func Use() -> i32 { let values = [1, 2")]
    [InlineData("rules for Pipe {")]
    public void IncompleteInput_EndsTheParse(string source)
    {
        var unit = CompilationUnit.FromText("incomplete.scs", source);

        // The parser reports the missing token, so a silent result would mean the input was read as valid.
        Assert.NotEmpty(unit.Messages);
    }
}
