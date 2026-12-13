using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class ConstructionTests
{
    private static Type CompileGlobals()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "construction.scs"));

        return Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Globals");
    }

    // `Box::new(5)` has to allocate an instance through the declared constructor.
    [Fact]
    public void New_CreatesAnInstance()
    {
        var globals = CompileGlobals();
        var make = globals.GetMethod("make", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        var box = make.Invoke(null, null);

        Assert.NotNull(box);
        Assert.Equal("Box", box!.GetType().Name);
    }

    // `Box::Double(21)` calls the static member of the type, not a free function with the same name.
    [Fact]
    public void StaticMember_IsCalledOnTheType()
    {
        var globals = CompileGlobals();
        var run = globals.GetMethod("run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal(42, run.Invoke(null, null));
    }

    // The static member belongs to the type and must not carry a receiver.
    [Fact]
    public void StaticMember_HasNoReceiver()
    {
        var globals = CompileGlobals();
        var box = globals.Assembly.GetTypes().Single(type => type.Name == "Box");

        var doubleMethod = box.GetMethod("Double", BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);

        Assert.NotNull(doubleMethod);
        Assert.Equal(1, doubleMethod!.GetParameters().Length);
    }
}
