using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `func f((x, y): (i32, i32))` binds the parts of the argument to the pattern names, in order, before the body runs.
public class ParameterDestructuringTests
{
    private static Type Globals(string definitions)
    {
        var source = Path.Combine(Path.GetTempPath(), $"pattern_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, definitions);

        return CompilerRunner.ProgramGlobals(Assembly.LoadFrom(CompilerRunner.CompileWith([source])));
    }

    [Fact]
    public void TupleParameter_BindsEachElementByPosition()
    {
        var globals = Globals("""
            module App;

            func difference((x, y): (i32, i32)) -> i32
            {
                return x - y;
            }

            func call() -> i32
            {
                return difference((10, 4));
            }

            func main() { }
            """);

        var result = globals.GetMethod("call", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(6, result);
    }

    [Fact]
    public void PatternCountMismatch_IsAnError()
    {
        var source = Path.Combine(Path.GetTempPath(), $"pattern_bad_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            module App;

            func bad((x, y, z): (i32, i32)) -> i32
            {
                return x;
            }

            func main() { }
            """);

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("cannot fill 3 names", ex.Message);
    }
}
