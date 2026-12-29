using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `stackalloc` reserves a block on the stack for a number of elements and gives back a pointer to its first element,
// as C# does. The memory lives until the method returns, so no heap allocation is made.
public class StackallocTests
{
    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"stackalloc_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);

        return path;
    }

    [Fact]
    public void StackallocInt_GivesAPointerThatReadsAndWritesElements()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            public func second() -> i32 {
                let buffer: i32* = stackalloc i32[4];
                buffer[1] = 7;
                return buffer[1];
            }

            func main() { }
            """)], "--root-namespace", "StackallocOut"));

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("second", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(7, result);
    }

    [Fact]
    public void StackallocInt_DereferenceReadsTheFirstElement()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            public func first() -> i32 {
                let buffer: i32* = stackalloc i32[4];
                buffer[0] = 9;
                return *buffer;
            }

            func main() { }
            """)], "--root-namespace", "StackallocDerefOut"));

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("first", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(9, result);
    }

    [Fact]
    public void StackallocMutInt_GivesAWritableSpan()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            public func second() -> i32 {
                let buffer: System.Span<i32> = stackalloc mut i32[4];
                buffer[1] = 7;
                return buffer[1];
            }

            func main() { }
            """)], "--root-namespace", "StackallocSpanOut"));

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("second", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(7, result);
    }

    [Fact]
    public void StackallocInt_WithoutADeclaredTypeInfersAReadOnlySpan()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            public func first() -> i32 {
                let buffer = stackalloc i32[4];
                return buffer[0];
            }

            func main() { }
            """)], "--root-namespace", "StackallocInferredOut"));

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("first", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(0, result);
    }

    [Fact]
    public void StackallocInt_GivesAReadOnlySpan()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            public func first() -> i32 {
                let buffer: System.ReadOnlySpan<i32> = stackalloc i32[4];
                return buffer[0];
            }

            func main() { }
            """)], "--root-namespace", "StackallocReadOnlyOut"));

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("first", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(0, result);
    }
}
