using Xunit;

namespace CompilerCompatibility.Tests;

// `mixin Holds<T, U = string>` declares a default for a type parameter of a mixin, which an include may leave out.
public class MixinTypeParameterDefaultTests
{
    [Fact]
    public void MixinDefault_FillsTheTypeParameterLeftOut()
    {
        // `label()` returns `U`, which takes the default `string`, so assigning it to a string compiles.
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "mixin-type-parameter-default.scs");
        var dll = CompilerRunner.Compile(source, null, null, "MixinTypeParameterDefaultOut");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void MixinTypeParameterWithoutDefault_LeftOut_NamesTheParameter()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "mixin-type-parameter-missing-default.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("'U' has no default", ex.Message, StringComparison.Ordinal);

        // The error sits at the include, which is on line 7 of the fixture, not at the mixin declaration.
        Assert.Contains("mixin-type-parameter-missing-default.scs:7:", ex.Message, StringComparison.Ordinal);
    }
}
