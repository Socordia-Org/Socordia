using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A class without a declared constructor gets a public parameterless constructor, as C# does.
public class ClassDefaultConstructorTests
{
    private static Assembly Compile() =>
        Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "class-default-constructor.scs")));

    [Fact]
    public void ClassWithoutConstructor_HasAPublicParameterlessConstructor()
    {
        var counter = Compile().GetTypes().Single(type => type.Name == "Counter");

        // The class also gets a constructor that takes its fields, so the parameterless one is picked out by its parameters.
        var ctor = Assert.Single(counter.GetConstructors(BindingFlags.Public | BindingFlags.Instance),
            candidate => candidate.GetParameters().Length == 0);

        Assert.True(ctor.IsPublic);
    }

    [Fact]
    public void Fields_TakeTheirDeclaredDefaults()
    {
        var assembly = Compile();
        var counterType = assembly.GetTypes().Single(type => type.Name == "Counter");

        var counter = Activator.CreateInstance(counterType)!;

        Assert.Equal(5, counterType.GetField("Count", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(counter));
    }

    [Fact]
    public void Fields_WithoutAValue_TakeTheDefaultOfTheirType()
    {
        var assembly = Compile();
        var counterType = assembly.GetTypes().Single(type => type.Name == "Counter");

        var counter = Activator.CreateInstance(counterType)!;

        Assert.Null(counterType.GetField("Name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(counter));
    }

    [Fact]
    public void DerivedClassWithoutConstructor_UsesTheBaseParameterlessConstructor()
    {
        var assembly = Compile();
        var derived = assembly.GetTypes().Single(type => type.Name == "Derived");

        var instance = Activator.CreateInstance(derived)!;

        var seed = derived.BaseType!.GetField("Seed", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!;
        Assert.Equal(3, seed.GetValue(instance));
    }

    [Fact]
    public void DerivedClassWithoutInitializers_ChainsToBaseConstructorWithDefaults()
    {
        var assembly = Compile();
        var child = assembly.GetTypes().Single(type => type.Name == "UntypedChild");

        var instance = Activator.CreateInstance(child)!;

        var tag = child.BaseType!.GetField("Tag", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!;
        Assert.Equal(0, tag.GetValue(instance));
    }

    [Fact]
    public void ClassWithExplicitConstructor_DoesNotGetAParameterlessConstructor()
    {
        var explicitType = Compile().GetTypes().Single(type => type.Name == "OnlyExplicit");

        Assert.DoesNotContain(explicitType.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance),
            candidate => candidate.GetParameters().Length == 0);
    }
}
