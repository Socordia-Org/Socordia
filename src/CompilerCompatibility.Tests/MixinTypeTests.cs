using System.Reflection;
using Socordia.Core.CompilerService;
using Xunit;

namespace CompilerCompatibility.Tests;

// A mixin declaration becomes a type in the assembly, before the expansion removes the declaration. The type stays
// empty and is marked with MixinAttribute, so a tool finds the mixin and knows which kinds of type it fits.
public class MixinTypeTests
{
    // The output gets a namespace of its own, so it can be loaded beside the output of another test that compiles the
    // same way - both would otherwise be one assembly identity.
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "marker.scs")],
            "--root-namespace", "MixinTypeTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    [Fact]
    public void Mixin_BecomesAnEmptyType()
    {
        var mixin = Named("Shout");

        // A static class, so nothing constructs it and no constructor is generated for it.
        Assert.True(mixin.IsAbstract);
        Assert.True(mixin.IsSealed);

        Assert.Empty(mixin.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
                                      BindingFlags.Static | BindingFlags.DeclaredOnly));
    }

    [Fact]
    public void MixinType_CarriesTheKindsItFits()
    {
        var attribute = Assert.Single(Named("Shout").GetCustomAttributesData(),
            data => data.AttributeType.Name == "MixinAttribute");

        Assert.Equal("Socordia.Core.CompilerService.MixinAttribute", attribute.AttributeType.FullName);

        // One flags value, because an attribute argument cannot be a list.
        var kinds = Assert.Single(attribute.ConstructorArguments);
        Assert.Equal("Socordia.Core.CompilerService.MixinKinds", kinds.ArgumentType.FullName);

        var expected = MixinKinds.Class | MixinKinds.Struct;
        Assert.Equal((int)expected, Convert.ToInt32(kinds.Value));
    }

    // Without a `for` clause a mixin fits every kind.
    [Fact]
    public void MixinWithoutTargetKinds_FitsEveryKind()
    {
        var attribute = Assert.Single(Named("Tagged").GetCustomAttributesData(),
            data => data.AttributeType.Name == "MixinAttribute");

        Assert.Equal((int)MixinKinds.Any, Convert.ToInt32(Assert.Single(attribute.ConstructorArguments).Value));
    }

    // The marker is added beside the expansion, which still writes the mixin's members into the type that includes it.
    [Fact]
    public void TypeIncludingTheMixin_StillGetsTheMember()
    {
        Assert.NotNull(Named("Pipe").GetMethod("Shout", BindingFlags.Public | BindingFlags.Instance));
    }
}
