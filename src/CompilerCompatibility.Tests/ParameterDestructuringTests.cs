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

    // A type with a Deconstruct method binds its names to the out parameters, as the `let (x, y)` statement does.
    [Fact]
    public void DeconstructParameter_BindsItsOutParameters()
    {
        var globals = Globals("""
            module App;

            public class Point
            {
                let X: i32;
                let Y: i32;

                public constructor(x: i32, y: i32) { X = x; Y = y; }

                public func Deconstruct(out x: i32, out y: i32) { x = X; y = Y; }
            }

            func length((x, y): Point) -> i32
            {
                return x * x + y * y;
            }

            func call() -> i32
            {
                return length(Point::new(3, 4));
            }

            func main() { }
            """);

        var result = globals.GetMethod("call", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(25, result);
    }

    // A pattern may nest, so `((x, y), z)` takes the parts of a tuple inside a tuple.
    [Fact]
    public void NestedPattern_BindsTheInnerTuple()
    {
        var globals = Globals("""
            module App;

            func sum(((x, y), z): ((i32, i32), i32)) -> i32
            {
                return x + y + z;
            }

            func call() -> i32
            {
                return sum(((1, 2), 3));
            }

            func main() { }
            """);

        var result = globals.GetMethod("call", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(6, result);
    }

    // A pattern name is an ordinary parameter, so it can be assigned only when the pattern is declared `mut`.
    [Fact]
    public void MutablePattern_NameCanBeAssigned()
    {
        var globals = Globals("""
            module App;

            func bump(mut (x, y): (i32, i32)) -> i32
            {
                x = x + 10;
                return x + y;
            }

            func call() -> i32
            {
                return bump((1, 2));
            }

            func main() { }
            """);

        var result = globals.GetMethod("call", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(13, result);
    }

    // The proposal allows a pattern only on a plain parameter, so an out parameter with a pattern is an error.
    [Fact]
    public void PatternOnOutParameter_IsAnError()
    {
        var source = Path.Combine(Path.GetTempPath(), $"pattern_out_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            module App;

            func bad(out (x, y): (i32, i32)) { }

            func main() { }
            """);

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("pattern", ex.Message, StringComparison.OrdinalIgnoreCase);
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
