using System.Collections.Immutable;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `[...]` creates the collection type its target expects and fills it through `Add`.
public class CollectionInitializerTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "collection-initializer.scs"))));

    private static Type Globals => CompilerRunner.ProgramGlobals(Compiled.Value);

    private static T Call<T>(string name) =>
        (T)Globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;

    [Fact]
    public void List_CreatesAndFillsTheTargetType()
    {
        Assert.Equal([1, 2, 3], Call<List<int>>("listLiteral"));
    }

    [Fact]
    public void List_EmptyLiteralIsAnEmptyCollection()
    {
        Assert.Equal(0, Call<int>("emptyList"));
    }

    [Fact]
    public void List_ReturnTypeIsATarget()
    {
        Assert.Equal([4, 5], Call<List<int>>("returnedList"));
    }

    [Fact]
    public void List_ArgumentTypeIsATarget()
    {
        Assert.Equal(3, Call<int>("listArgument"));
    }

    [Fact]
    public void List_AssignmentTargetIsUsed()
    {
        Assert.Equal(2, Call<int>("assignedList"));
    }

    [Fact]
    public void List_ElementsAreConvertedImplicitly()
    {
        Assert.Equal(6L, Call<long>("widenedList"));
    }

    [Fact]
    public void Dictionary_CreatesAndFillsPairs()
    {
        Assert.Equal(3, Call<int>("dictionaryLiteral"));
    }

    [Fact]
    public void Dictionary_EmptyLiteralIsAnEmptyCollection()
    {
        Assert.Equal(0, Call<int>("emptyDictionary"));
    }

    [Fact]
    public void Dictionary_ReturnTypeIsATarget()
    {
        var map = Call<Dictionary<string, int>>("returnedDictionary");

        Assert.Equal(2, map.Count);
        Assert.Equal(10, map["a"]);
        Assert.Equal(20, map["b"]);
    }

    [Fact]
    public void List_SpreadAppendsTheSourceElements()
    {
        Assert.Equal([0, 1, 2, 3], Call<List<int>>("spreadList"));
    }

    [Fact]
    public void List_TuplesRemainElementValues()
    {
        Assert.Equal(2, Call<int>("tupleList"));
    }

    [Fact]
    public void Array_StaysTheFallbackWithoutTargetType()
    {
        Assert.Equal([1, 2, 3], Call<ImmutableArray<int>>("arrayFallback").ToArray());
    }

    [Fact]
    public void Array_TargetTypeCreatesAnImmutableArray()
    {
        Assert.Equal([4, 5], Call<ImmutableArray<int>>("typedArray").ToArray());
    }

    [Fact]
    public void MutableArrayTargetCreatesAClrArray()
    {
        Assert.Equal([4, 5], Call<int[]>("mutableArray"));
    }

    [Fact]
    public void SequenceInterfaceStillCreatesAnArray()
    {
        Assert.Equal([6, 7], Call<IEnumerable<int>>("sequenceFallback"));
    }

    [Fact]
    public void CustomCollection_UsesItsAddMethod()
    {
        Assert.Equal(4, Call<int>("customCollection"));
    }

    [Fact]
    public void CustomCollection_OverloadedAddMethodsAreResolvedPerEntry()
    {
        Assert.Equal(3, Call<int>("overloadedCollection"));
    }

    [Fact]
    public void CustomCollection_SingleAndPairAddMethodsCanBeMixed()
    {
        Assert.Equal(3, Call<int>("mixedCollection"));
    }
}
