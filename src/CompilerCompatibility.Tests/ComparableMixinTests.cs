using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `includes Comparable` orders a type by its fields in turn, each with its own CompareTo, so a string field takes part.
public class ComparableMixinTests
{
    // The standard mixins come from the base library, so the fixture is compiled with them.
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "comparable.scs"), .. CompilerRunner.BaseMixinSources],
        "--root-namespace", "ComparableMixinOut", "--output-type", "Library")));

    private static int Compare(string name) =>
        (int)CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod(name)!.Invoke(null, null)!;

    [Fact]
    public void StringField_OrdersTheValues()
    {
        Assert.Equal(-1, Compare("smallerName"));
    }

    [Fact]
    public void EqualValues_CompareAsEqual()
    {
        Assert.Equal(0, Compare("equalEntries"));
    }

    [Fact]
    public void FirstDifferingField_DecidesTheOrder()
    {
        Assert.Equal(1, Compare("firstFieldWins"));
    }
}
