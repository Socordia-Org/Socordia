using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class BodylessFunctionTests
{
    // Regression: a body-less function must return a value matching its signature.
    // Before the fix the verifier rejected the bare `ret` for non-void functions.
    [Fact]
    public void BodylessFunction_ReturnsTypedDefault()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "empty_body.scs"));
        var asm = Assembly.LoadFrom(dll);
        var globals = asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals");

        var prim = globals.GetMethod("prim", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.Equal(typeof(int), prim.ReturnType);
        Assert.Equal(0, prim.Invoke(null, null));

        var ptr = globals.GetMethod("ptr", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.True(ptr.ReturnType.IsPointer);
        ptr.Invoke(null, null);
    }
}
