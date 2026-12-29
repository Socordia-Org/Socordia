using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `fixed let p = numbers { ... }` binds `p` to the address of the first element of a mutable array for the block. A write
// through `p` changes the array the block was given.
public class FixedStatementTests
{
    // The base library, compiled once as a reference. `fixed` over an immutable array binds a `ReadonlyPointer<T>` from it.
    private static readonly Lazy<string> BaseLibrary = new(() =>
        CompilerRunner.CompileWith(CompilerRunner.BaseLibrarySources, "--root-namespace", "Socordia.Base",
            "--output-type", "Library"));

    private static Type Globals(string definitions)
    {
        var source = Path.Combine(Path.GetTempPath(), $"fixed_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, definitions);

        var dll = CompilerRunner.CompileWith([source], "--reference", BaseLibrary.Value);

        var context = new System.Runtime.Loader.AssemblyLoadContext($"fixed-{Guid.NewGuid():N}", isCollectible: false);
        context.LoadFromAssemblyPath(BaseLibrary.Value);

        return CompilerRunner.ProgramGlobals(context.LoadFromAssemblyPath(dll));
    }

    [Fact]
    public void WriteThroughThePointer_ChangesTheMutableArray()
    {
        var globals = Globals("""
            module App;

            func writeSecond() -> i32
            {
                let numbers : mut i32[] = [2, 3, 5, 8];

                fixed let p = numbers {
                    p[1] = 30;
                }

                return numbers[1];
            }

            func main() { }
            """);

        var result = globals.GetMethod("writeSecond", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(30, result);
    }

    // A `return` inside the block leaves it early. The value is returned and the array stays usable after the block.
    [Fact]
    public void EarlyReturnFromTheBlock_ReturnsTheValueAndReleasesTheArray()
    {
        var globals = Globals("""
            module App;

            func earlyReturn(numbers: mut i32[]) -> i32
            {
                fixed let p = numbers {
                    p[1] = 30;
                    return p[1];
                }
            }

            func readBack() -> i32
            {
                let numbers : mut i32[] = [2, 3, 5, 8];
                let first = earlyReturn(numbers);
                return first + numbers[1];
            }

            func main() { }
            """);

        var result = globals.GetMethod("readBack", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(60, result);
    }

    // A write through the read-only pointer of an immutable array has no setter, so it is a compile error.
    [Fact]
    public void WriteThroughAnImmutableArrayPointer_IsACompileError()
    {
        var source = Path.Combine(Path.GetTempPath(), $"fixed_write_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            module App;

            func writeFirst() -> i32
            {
                let numbers : i32[] = [2, 3, 5, 8];

                fixed let p = numbers {
                    p[0] = 9;
                }

                return 0;
            }

            func main() { }
            """);

        var ex = Assert.ThrowsAny<Exception>(() =>
            CompilerRunner.CompileWith([source], "--reference", BaseLibrary.Value));

        Assert.Contains("Indexing requires an array or a type with an indexer", ex.Message);
    }

    [Fact]
    public void ReadThroughThePointer_ReadsAnImmutableArray()
    {
        var globals = Globals("""
            module App;

            func readFirst() -> i32
            {
                let numbers : i32[] = [2, 3, 5, 8];

                fixed let p = numbers {
                    return p[0];
                }
            }

            func main() { }
            """);

        var result = globals.GetMethod("readFirst", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(2, result);
    }
}
