using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `Packable` writes the fields of an instance into bytes and reads them back into another instance.
public class PackableMixinTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "packable.scs"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "Packable.scs")
        ], "--root-namespace", "PackableMixinTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    // The fields are written in declaration order, in the layout of the runtime: an `i32` as four bytes, an `f64` as
    // eight, a `string` with its length in front and a `bool` as one byte.
    [Fact]
    public void Pack_WritesTheFieldsInOrder()
    {
        var expected = new byte[]
        {
            7, 0, 0, 0, // Id: i32
            0, 0, 0, 0, 0, 0, 4, 64, // Size: f64, little-endian 2.5
            3, 97, 98, 99, // Name: the length, then "abc"
            1 // Flag: true
        };

        Assert.Equal(expected, (byte[])Call("packedRecord")!);
    }

    // What `Pack` wrote reaches the same fields again when `Unpack` reads it.
    [Fact]
    public void Unpack_ReadsWhatPackWrote() => Assert.Equal(true, Call("roundTripRecord"));

    // A struct packs and unpacks the same way; its `Unpack` writes through the pointer to the value.
    [Fact]
    public void Unpack_WorksForAStruct() => Assert.Equal(34, Call("roundTripStruct"));
}
