using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `ToString` writes the name of the type and its fields, and it replaces the member of the runtime.
public class ToStringMixinTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "to-string.scs"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "ToString.scs")
        ], "--root-namespace", "ToStringMixinTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == arguments.Length)
            .Invoke(arguments);

    // A number and a string field become their text, the type name comes first.
    [Fact]
    public void ToString_WritesTheFields()
    {
        var named = New(Named("Named"), 7, "abc");

        Assert.Equal("Named(7, abc)", named.ToString());
    }

    // The generated member replaces the one of the runtime, so a call through `object` reaches it.
    [Fact]
    public void ToString_OverridesTheRuntimeMember()
    {
        var named = New(Named("Named"), 7, "abc");

        Assert.Equal("Named(7, abc)", ((object)named).ToString());
    }

    // A struct works the same way, and a call on the value itself reaches the member as well.
    [Fact]
    public void ToString_WorksForAStruct()
    {
        var globals = Named("Globals");
        var call = globals.GetMethod("pointText", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal("Point(1, 2)", call.Invoke(null, null));
    }

    // The same holds for a value type once it is boxed, so a call through `object` reaches the override as well.
    [Fact]
    public void ToString_OfABoxedStruct_ReachesTheOverride()
    {
        var point = Named("Point");
        var instance = New(point, 1, 2);

        Assert.Equal("Point(1, 2)", ((object)instance).ToString());
    }

    // The member decides how the value appears in text, so a join with `+` uses it too.
    [Fact]
    public void ToString_IsUsedWhenAValueIsJoinedWithText()
    {
        var globals = Named("Globals");
        var call = globals.GetMethod("pointLabel", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal("point: Point(1, 2)", call.Invoke(null, null));
    }
}