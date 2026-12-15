using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// An abstract base class declares members without a body; a derived class overrides them with `override`.
public class AbstractOverrideTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "abstract-override.scs"))));

    [Fact]
    public void AbstractMember_IsAbstractAndVirtual()
    {
        var animal = Compiled.Value.GetTypes().Single(type => type.Name == "Animal");

        Assert.True(animal.IsAbstract);
        var sound = animal.GetMethod("Sound", BindingFlags.Public | BindingFlags.Instance)!;
        Assert.True(sound.IsAbstract);
        Assert.True(sound.IsVirtual);
    }

    [Fact]
    public void DerivedOverride_IsCalledThroughTheBaseReference()
    {
        var globals = Compiled.Value.GetTypes().Single(type => type.Name == "Globals");
        var dogType = Compiled.Value.GetTypes().Single(type => type.Name == "Dog");
        var dog = Activator.CreateInstance(dogType)!;

        var soundOf = globals.GetMethod("soundOf", BindingFlags.Public | BindingFlags.Static)!;
        var kindOf = globals.GetMethod("kindOf", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal("Wuff", soundOf.Invoke(null, [dog]));
        Assert.Equal("dog", kindOf.Invoke(null, [dog]));
    }
}
