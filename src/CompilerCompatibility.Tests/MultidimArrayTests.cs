using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class MultidimArrayTests
{
    // Regression: `arr[i, j]` on a multi-dimensional array must read that element instead of failing to compile.
    [Fact]
    public void MultidimIndex_ReadsElementAtGivenIndices()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "multidim_array.scs"));
        var asm = Assembly.LoadFrom(dll);
        var globals = asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals");

        var read = globals.GetMethod("read", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        var array = new int[2, 3];
        array[1, 2] = 42;

        Assert.Equal(42, read.Invoke(null, [array]));
    }

    // Regression: `arr[i, j] = value` must write the element instead of silently dropping the assignment.
    [Fact]
    public void MultidimIndex_WritesElementAtGivenIndices()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "multidim_write.scs"));
        var asm = Assembly.LoadFrom(dll);
        var globals = asm.GetTypes().Single(t => t.FullName!.EndsWith(".Globals") || t.FullName == "Globals");

        var write = globals.GetMethod("write", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        var array = new int[2, 3];

        write.Invoke(null, [array, 7]);

        Assert.Equal(7, array[1, 2]);
    }
}
