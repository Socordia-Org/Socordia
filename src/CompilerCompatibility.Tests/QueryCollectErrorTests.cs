using Xunit;

namespace CompilerCompatibility.Tests;

// A collection that is not list or array needs a constructor lookup, which is not implemented, so it is reported.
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
    public void Collect_OfAnUnknownKind_IsReportedAsNotImplemented()
    {
        var message = CompileError("""
            func f(values: i32[]) -> IEnumerable<i32> {
                return from x in values collect seq;
            }
            """);

        Assert.Contains("'collect seq' is not implemented yet", message);
        Assert.Contains("'collect mut array'", message);
    }
}
