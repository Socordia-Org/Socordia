using System.Reflection;
using System.Runtime.InteropServices;
using Xunit;

namespace CompilerCompatibility.Tests;

// `union Name { let field: Type = offset; ... }` is a struct with explicit layout whose fields share memory at the
// offsets written after `=`.
public class MemoryUnionTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "memory-union.scs"),
            null, null, "MemoryUnionTestOut")));

    private static Type UnionType(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void MemoryUnion_IsAnExplicitLayoutValueType()
    {
        var number = UnionType("Number");
        Assert.True(number.IsValueType);
        Assert.True(number.IsExplicitLayout);
        Assert.Equal(LayoutKind.Explicit, number.StructLayoutAttribute!.Value);
        Assert.Equal(0, Marshal.OffsetOf(number, "Whole").ToInt32());
        Assert.Equal(0, Marshal.OffsetOf(number, "Part").ToInt32());
        Assert.Equal(4, Marshal.SizeOf(number));
    }

    [Fact]
    public void MemoryUnion_FieldsOverlapInMemory()
    {
        Assert.Equal(18, Call("overlappingWritePart"));
        Assert.Equal((short)258, Call("overlappingWriteWhole"));
    }

    [Fact]
    public void MemoryUnion_RespectsWrittenOffsets()
    {
        var sprite = UnionType("Sprite");
        Assert.Equal(0, Marshal.OffsetOf(sprite, "Full").ToInt32());
        Assert.Equal(0, Marshal.OffsetOf(sprite, "Left").ToInt32());
        Assert.Equal(2, Marshal.OffsetOf(sprite, "Right").ToInt32());
        Assert.Equal(4, Marshal.SizeOf(sprite));
        Assert.Equal((short)0, Call("explicitOffsetKeepsOtherFieldZero"));
        Assert.Equal((short)9, Call("explicitOffsetReadsWrittenField"));
    }
}
