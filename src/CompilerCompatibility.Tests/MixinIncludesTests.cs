using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A mixin that includes other mixins brings their members to every type that includes it.
public class MixinIncludesTests
{
    // The standard mixins come from the base library, so the fixture is compiled with them.
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "mixin-includes.scs"), .. CompilerRunner.BaseMixinSources],
        "--root-namespace", "MixinIncludesOut", "--output-type", "Library")));

    private static MethodInfo Function(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)!.GetMethod(name)!;

    [Fact]
    public void IncludedMixinEquality_IsAvailableOnTheType()
    {
        Assert.True((bool)Function("sameAsCopy").Invoke(null, null)!);
    }

    [Fact]
    public void IncludedMixinHashing_IsAvailableOnTheType()
    {
        Assert.True((bool)Function("hashesMatch").Invoke(null, null)!);
    }
}
