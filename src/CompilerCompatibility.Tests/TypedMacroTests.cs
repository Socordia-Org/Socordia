using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class TypedMacroTests
{
    // Regression: a typed macro call is expanded in the body compilation, so its template is compiled into main.
    [Fact]
    public void TypedMacro_IsExpandedIntoTheBody()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "typed_macro.scs"));
        var asm = Assembly.LoadFrom(dll);
        var globals = asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals");

        var main = globals.GetMethod("main", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.True(main.GetMethodBody()!.GetILAsByteArray()!.Length > 1);
    }
}
