using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `Collection` and `Iterator` wrap an array field of a type: the first adds indexed access and the count, the second
// walks the array with a cursor.
public class CollectionMixinTests
{
    private static readonly Lazy<Type> Globals = new(() =>
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "collection-mixins.scs");
        var dll = CompilerRunner.CompileWith([source, .. CompilerRunner.BaseMixinSources]);

        return Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Globals");
    });

    private static object? Call(string name) => Globals.Value.GetMethod(name)!.Invoke(null, null);

    [Fact]
    public void Collection_CountIsTheLengthOfTheArray()
    {
        Assert.Equal(3, Call("bagCount"));
    }

    [Fact]
    public void Collection_IsEmptyChecksTheLength()
    {
        Assert.Equal(false, Call("bagIsEmpty"));
        Assert.Equal(true, Call("bagEmpty"));
    }

    [Fact]
    public void Collection_FirstAndLastReadTheEnds()
    {
        Assert.Equal(406, Call("bagFirstAndLast"));
    }

    [Fact]
    public void Collection_AtAndPutReadAndWriteAnElement()
    {
        Assert.Equal(93, Call("bagAtAndPut"));
    }

    [Fact]
    public void Iterator_NextWalksTheArrayUntilHasNextIsFalse()
    {
        Assert.Equal(6, Call("cursorSum"));
    }

    [Fact]
    public void Iterator_ResetStartsAtTheFirstElementAgain()
    {
        Assert.Equal(44, Call("cursorReset"));
    }
}
