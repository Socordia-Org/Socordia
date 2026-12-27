using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class IncludesLibraryTests
{
    [Fact]
    public void IncludedMixins_AreAppliedFromTheTemplateOfALibrary()
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "includes-library.scs"), "IncludesLib");
        var consumer = Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "includes-consumer.scs"), library,
            "IncludesLib", "IncludesConsumer"));

        var point = consumer.GetTypes().Single(type => type.Name == "Point");

        Assert.Equal(3, point.GetMethod("Step")!.Invoke(Activator.CreateInstance(point), null));
    }
}
