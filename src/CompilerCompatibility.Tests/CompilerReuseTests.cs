using SocordiaC;
using Xunit;

#pragma warning disable CA2252 // the compiler's driver settings derive from a type that uses preview features

namespace CompilerCompatibility.Tests;

// `default` and declarations without a value must report a diagnostic for a type that has no default, and a compilation
// must not be affected by one that ran before it in the same process, as happens in a reused MSBuild node.
public class CompilerReuseTests
{
    [Theory]
    [InlineData("func main() { let x: Point = default; }", "Type 'Point' not found")]
    [InlineData("func main() { let x: Point; }", "Type 'Point' not found")]
    [InlineData("func main() { let x = default(Point); }", "Type 'Point' not found")]
    [InlineData("func f() -> Point { return default; }\nfunc main() { }", "Type 'Point' not found")]
    [InlineData("func main() { let x: none; }", "A variable cannot have the type none")]
    [InlineData("func main() { return default; }", "Cannot return a value from a function that returns none")]
    public void DefaultWithoutAType_IsReportedInsteadOfCrashing(string code, string expected)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.Compile(Write(code)));

        Assert.Contains(expected, ex.Message);
        Assert.DoesNotContain("NotSupportedException", ex.Message);
    }

    [Fact]
    public async Task FailedCompilation_DoesNotAffectTheNextOne()
    {
        var failed = await CompileInProcess("func main() { let x: Point = default; }");
        var next = await CompileInProcess("func main() { }");

        Assert.True(failed.HasErrors);
        Assert.False(next.HasErrors, string.Join("\n", next.Messages.Select(message => message.Text)));
    }

    private static async Task<Driver> CompileInProcess(string code)
    {
        var driver = Driver.Create(new DriverSettings
        {
            Sources = [Write(code)],
            RootNamespace = $"Out{Guid.NewGuid():N}",
            OutputPath = Path.Combine(Path.GetTempPath(), $"reuse_{Guid.NewGuid():N}.dll")
        });
        await driver.Compile();

        return driver;
    }

    private static string Write(string code)
    {
        var source = Path.Combine(Path.GetTempPath(), $"reuse_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, $"module App;\n{code}\n");

        return source;
    }
}
