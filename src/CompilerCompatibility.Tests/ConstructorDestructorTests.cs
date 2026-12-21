using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class ConstructorDestructorTests
{
    private static Type CompileResource()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "constructor-destructor.scs"));

        return Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Resource");
    }

    // A constructor is the runtime's .ctor, so it carries the special-name flags and takes the declared parameters.
    [Fact]
    public void Constructor_IsEmittedAsCtor()
    {
        var resource = CompileResource();

        // The compiler also gives a class a parameterless constructor, so the declared one is the one with a parameter.
        var ctor = Assert.Single(resource.GetConstructors(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly),
            candidate => candidate.GetParameters().Length == 1);

        Assert.Equal(".ctor", ctor.Name);
        Assert.True(ctor.IsSpecialName);
        Assert.Equal(1, ctor.GetParameters().Length);
        Assert.Equal("String", ctor.GetParameters()[0].ParameterType.Name);
    }

    // A constructor that takes the type itself, like a copy constructor, must not be mistaken for the parameterless
    // constructor the compiler adds, so both exist.
    [Fact]
    public void Constructor_TakingItsOwnType_KeepsTheParameterlessConstructor()
    {
        var source = Path.Combine(Path.GetTempPath(), $"selfctor_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            public class Entry
            {
                let Value: i32;

                constructor(original: Entry)
                {
                    Value = original.Value + 100;
                }
            }
            """);

        var entry = Assembly.LoadFrom(CompilerRunner.CompileLibrary(source, "SelfConstructorOut")).GetTypes()
            .Single(type => type.Name == "Entry");

        var counts = entry.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                                           | BindingFlags.DeclaredOnly)
            .Select(constructor => constructor.GetParameters().Length)
            .Order();

        Assert.Equal([0, 1], counts);
    }

    // The destructor is compiler-only: it has a name that is not a valid source identifier, is marked
    // compiler-generated, and cannot be invoked as `dtor` from Socordia or C# source code.
    [Fact]
    public void Destructor_IsCompilerGeneratedAndHiddenFromCSharp()
    {
        var resource = CompileResource();

        Assert.Null(resource.GetMethod("dtor",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly));

        var dtor = resource.GetMethod("<dtor>",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.NotNull(dtor);
        Assert.NotNull(dtor!.GetCustomAttribute<System.Runtime.CompilerServices.CompilerGeneratedAttribute>());
        Assert.False(dtor.IsVirtual);
        Assert.False(dtor.IsSpecialName);
        Assert.Equal(0, dtor.GetParameters().Length);
    }

    // Only the finalizer is the runtime's Finalize override, which the collector calls.
    [Fact]
    public void Finalizer_OverridesFinalize()
    {
        var resource = CompileResource();

        var finalize = resource.GetMethod("Finalize",
            BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.NotNull(finalize);
        Assert.True(finalize!.IsVirtual);
        Assert.True(finalize.IsFamily);
    }
}
