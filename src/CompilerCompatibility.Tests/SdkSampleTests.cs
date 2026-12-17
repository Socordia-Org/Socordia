using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// End-to-end check of the SDK sample: its program is compiled by the compiler of this repository and its `main` is run.
// The output is captured, so the test asserts what the program prints rather than only that it runs.
public class SdkSampleTests
{
    [Fact]
    public void SampleProgram_PrintsHelloWorld()
    {
        var source = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "SdkSample",
            "program.scs"));
        var dll = CompilerRunner.Compile(source);
        var asm = Assembly.LoadFrom(dll);

        var main = asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals")
            .GetMethod("main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        var output = new StringWriter();
        var previous = Console.Out;
        Console.SetOut(output);
        try
        {
            main.Invoke(null, null);
        }
        finally
        {
            Console.SetOut(previous);
        }

        Assert.Equal("Hello World", output.ToString().TrimEnd('\r', '\n'));
    }
}
