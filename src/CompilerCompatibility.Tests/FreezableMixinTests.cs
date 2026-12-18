using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `Freezable` adds `Freeze`, `IsFrozen` and `EnsureMutable`: after `Freeze` a member that asks `EnsureMutable` throws.
public class FreezableMixinTests
{
    // The output gets a namespace of its own, so it can be loaded beside the output of another test that compiles the
    // same way - both would otherwise be one assembly identity.
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "freezable.scs"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "Freezable.scs")
        ], "--root-namespace", "FreezableMixinTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == arguments.Length)
            .Invoke(arguments);

    private static object? Call(object target, string name, params object[] arguments) =>
        target.GetType().GetMethod(name, BindingFlags.Public | BindingFlags.Instance)!.Invoke(target, arguments);

    private static bool IsFrozen(object target) =>
        (bool)Call(target, "get_IsFrozen")!;

    // The field constructor takes the state last, so a value is built unfrozen with alse.
    [Fact]
    public void NewValue_IsNotFrozen()
    {
        var settings = New(Named("Settings"), 3, false);

        Assert.False(IsFrozen(settings));
        Assert.Equal(3, Call(settings, "GetVolume"));
    }

    [Fact]
    public void BeforeFreeze_AMemberCanChangeTheValue()
    {
        var settings = New(Named("Settings"), 3, false);

        Call(settings, "SetVolume", 5);

        Assert.Equal(5, Call(settings, "GetVolume"));
    }

    [Fact]
    public void Freeze_MakesTheValueFrozen()
    {
        var settings = New(Named("Settings"), 3, false);

        Call(settings, "Freeze");

        Assert.True(IsFrozen(settings));
    }

    [Fact]
    public void AfterFreeze_ChangingTheValueThrows()
    {
        var settings = New(Named("Settings"), 3, false);
        Call(settings, "Freeze");

        var thrown = Assert.Throws<TargetInvocationException>(() => Call(settings, "SetVolume", 9));

        Assert.IsType<InvalidOperationException>(thrown.InnerException);
        Assert.Equal(3, Call(settings, "GetVolume"));
    }

    [Fact]
    public void Freeze_Twice_KeepsTheValueFrozen()
    {
        var settings = New(Named("Settings"), 3, false);

        Call(settings, "Freeze");
        Call(settings, "Freeze");

        Assert.True(IsFrozen(settings));
    }

    [Fact]
    public void ConstructedFrozen_RejectsChangesFromTheStart()
    {
        var settings = New(Named("Settings"), 3, true);

        Assert.True(IsFrozen(settings));
        Assert.Throws<TargetInvocationException>(() => Call(settings, "SetVolume", 9));
    }

    [Fact]
    public void Struct_CanIncludeTheMixin()
    {
        var point = Named("Point");

        Assert.True(point.IsValueType);
        Assert.NotNull(point.GetMethod("get_IsFrozen", BindingFlags.Public | BindingFlags.Instance));
    }
}
