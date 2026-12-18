using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `includes Hashing` combines every field with System.HashCode, so a field that is not a number takes part as well.
public class HashingMixinTests
{
    // The standard mixins come from the base library, so the fixture is compiled with them.
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "hashing.scs"), .. CompilerRunner.BaseMixinSources],
        "--root-namespace", "HashingMixinOut", "--output-type", "Library")));

    private static bool Check(string name) =>
        (bool)CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod(name)!.Invoke(null, null)!;

    [Fact]
    public void EqualValues_HashTheSame()
    {
        Assert.True(Check("sameValuesSameHash"));
    }

    [Fact]
    public void StringField_TakesPartInTheHash()
    {
        Assert.True(Check("differentLabelDifferentHash"));
    }
}
