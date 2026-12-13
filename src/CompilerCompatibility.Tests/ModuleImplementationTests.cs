using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class ModuleImplementationTests
{
    // The types of a document that declares a module live in the namespace of that module, so an implement block
    // has to find its target there. Before, only the root namespace was searched and the block failed.
    [Fact]
    public void ImplementBlock_FindsTheTypeOfItsModule()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "implement-in-module.scs"));
        var assembly = Assembly.LoadFrom(dll);
        var point = assembly.GetTypes().Single(type => type.Name == "Point");

        Assert.Equal("MixinDemo.Point", point.FullName);
        Assert.NotNull(point.GetMethod("Equals", new[] { point }));
    }
}