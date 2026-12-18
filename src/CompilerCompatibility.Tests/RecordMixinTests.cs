using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `includes Record` brings Equality, Serialize, Deserialize and DebugPrint to a type through a mixin that includes them.
public class RecordMixinTests
{
    // The standard mixins come from the base library, so the fixture is compiled with them.
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "record.scs"), .. CompilerRunner.BaseMixinSources],
        "--root-namespace", "RecordMixinOut", "--output-type", "Library")));

    private static bool Check(string name) =>
        (bool)CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod(name)!.Invoke(null, null)!;

    [Fact]
    public void EqualValues_CompareEqual()
    {
        Assert.True(Check("sameValues"));
    }

    [Fact]
    public void DifferentValues_CompareUnequal()
    {
        Assert.True(Check("differentValues"));
    }

    [Fact]
    public void EqualValues_HashTheSame()
    {
        Assert.True(Check("equalValuesHashTheSame"));
    }

    [Fact]
    public void Serialize_ThenDeserialize_RestoresTheSameValue()
    {
        Assert.True(Check("roundTrip"));
    }
}
