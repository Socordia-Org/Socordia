using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class HelloCompilationTests
{
    [Fact]
    public void EmittedAssembly_IsLoadable()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hello.scs"));

        // Regression: the emitted module must have an assembly identity, otherwise
        // the runtime refuses to load it ("The given assembly name was invalid").
        var asm = Assembly.LoadFrom(dll);

        Assert.NotNull(asm.GetName().Name);
    }

    [Fact]
    public void EmittedMain_Runs()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "hello.scs"));
        var asm = Assembly.LoadFrom(dll);

        var main = asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals").GetMethod("main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        main.Invoke(null, null);
    }
}
