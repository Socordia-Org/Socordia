using Xunit;

namespace CompilerCompatibility.Tests;

// Spread sources and inferred array literals report their errors at the spread entry or literal.
public class SpreadCollectionErrorTests
{
    private static string CompileError(string body)
    {
        var path = Path.Combine(Path.GetTempPath(), $"spread_error_{Guid.NewGuid():N}.scs");
        var source = $$"""
            import System;
            import System.Collections.Generic;

            {{body}}

            func main() { }
            """;

        try
        {
            File.WriteAllText(path, source);
            var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([path]));
            return ex.Message;
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Spread_MultidimensionalArray_IsRejected()
    {
        var message = CompileError("""
            func test(arr: i32[,]) {
                let values = [..arr];
            }
            """);

        Assert.Contains("Cannot spread a multidimensional array", message);
    }

    [Fact]
    public void Spread_AsyncSequence_IsRejected()
    {
        var message = CompileError("""
            func test(stream: IAsyncEnumerable<i32>) {
                let values = [..stream];
            }
            """);

        Assert.Contains("Cannot spread an asynchronous sequence", message);
    }

    [Fact]
    public void Spread_NonSequence_IsRejected()
    {
        var message = CompileError("""
            func test() {
                let values = [..42];
            }
            """);

        Assert.Contains("spread needs a one-dimensional array or IEnumerable<T>", message);
    }

    [Fact]
    public void Spread_IncompatibleElementType_IsRejected()
    {
        var message = CompileError("""
            func test(source: i64[]) {
                let values: i32[] = [..source];
            }
            """);

        Assert.Contains("cannot be added to an array of 'Int32'", message);
    }

    [Fact]
    public void Spread_MixedInferredElementTypes_NeedExplicitType()
    {
        var message = CompileError("""
            func test() {
                let ints = [1];
                let longs: i64[] = [2];
                let values = [..ints, ..longs];
            }
            """);

        Assert.Contains("All elements of an array literal must have the same type", message);
    }

    [Fact]
    public void EmptyUntypedLiteral_IsRejected()
    {
        var message = CompileError("""
            func test() {
                let values = [];
            }
            """);

        Assert.Contains("empty array literal needs a type", message);
    }
}
