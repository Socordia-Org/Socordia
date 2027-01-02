using Xunit;

namespace CompilerCompatibility.Tests;

// Custom collections resolve a type and require a compatible one-parameter constructor.
public class QueryCollectErrorTests
{
    private static string CompileError(string body)
    {
        var path = Path.Combine(Path.GetTempPath(), $"collect_error_{Guid.NewGuid():N}.scs");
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
    public void Collect_OfAnUnknownType_IsReportedClearly()
    {
        var message = CompileError("""
            func f(values: i32[]) -> IEnumerable<i32> {
                return from x in values collect MissingCollection;
            }
            """);

        Assert.Contains("Unknown collection type 'MissingCollection'", message);
    }

    [Fact]
    public void Collect_WithoutEnumerableConstructor_IsReportedClearly()
    {
        var message = CompileError("""
            func f(values: i32[]) -> Dictionary<i32, i32> {
                return from x in values collect Dictionary<i32, i32>;
            }
            """);

        Assert.Contains("no compatible constructor", message);
    }
}
