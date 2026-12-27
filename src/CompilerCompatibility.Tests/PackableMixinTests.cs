using System.Collections.Immutable;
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
        CompilerRunner.ProgramGlobals(Compiled.Value)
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

        Assert.Equal(expected, ((ImmutableArray<byte>)Call("packedRecord")!).ToArray());
    }

    // What `Pack` wrote reaches the same fields again when `Unpack` reads it.
    [Fact]
    public void Unpack_ReadsWhatPackWrote() => Assert.Equal(true, Call("roundTripRecord"));

    // A struct packs and unpacks the same way; its `Unpack` writes through the pointer to the value.
    [Fact]
    public void Unpack_WorksForAStruct() => Assert.Equal(34, Call("roundTripStruct"));

    // A field whose type is packable itself is packed by that type and gets its length in front, so the reader knows
    // where the field ends and the next one starts.
    [Fact]
    public void Pack_PacksAPackableFieldWithItsLengthInFront()
    {
        var expected = new byte[]
        {
            2, 97, 98, // Name: the length, then "ab"
            8, 0, 0, 0, // the number of bytes of the nested Size
            1, 0, 0, 0, // Dim.Width
            2, 0, 0, 0, // Dim.Height
            9, 0, 0, 0 // Count
        };

        Assert.Equal(expected, ((ImmutableArray<byte>)Call("packedBox")!).ToArray());
    }

    // The nested value is read back into the fields two levels deep, which for a struct means writing the changed copy
    // back into the field.
    [Fact]
    public void Unpack_ReachesTheFieldsOfAPackableField() => Assert.Equal(true, Call("roundTripNested"));

    // An array field writes its element count first, then every element. An element that is packable itself comes with
    // its own length in front.
    [Fact]
    public void Pack_WritesTheElementsOfAnArray()
    {
        var expected = new byte[]
        {
            1, 0, 0, 0, // Sizes: one element
            8, 0, 0, 0, // the number of bytes of that Size
            1, 0, 0, 0, // Sizes[0].Width
            2, 0, 0, 0, // Sizes[0].Height
            2, 0, 0, 0, // Ids: two elements
            4, 0, 0, 0, // Ids[0]
            5, 0, 0, 0 // Ids[1]
        };

        Assert.Equal(expected, ((ImmutableArray<byte>)Call("packedShelf")!).ToArray());
    }

    // Both kinds of array keep their length and every element through a round trip.
    [Fact]
    public void Unpack_ReadsAnArrayOfPrimitivesAndOfPackableTypes() => Assert.Equal(true, Call("roundTripArrays"));
    // The expander only selects a rule by the declared field type; what the rule does is the mixin's code. This mixin
    // builds text, so nothing in the mechanism depends on binary readers or writers.
    [Fact]
    public void FieldCode_ComesFromTheRulesOfTheMixin()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "custom-rules.scs")));

        var describe = CompilerRunner.ProgramGlobals(asm)
            .GetMethod("describe", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal("number, text", describe.Invoke(null, null));
    }
}
