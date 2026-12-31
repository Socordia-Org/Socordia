using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class VisitorDispatchMixinTests
{
    private static string Source => CompilerRunner.BaseMixinSources.Single(path =>
        Path.GetFileName(path) == "VisitorDispatch.scs");

    [Fact]
    public void ReferencedMixin_DispatchesBothFormsWithNormalOverloadResolution()
    {
        var library = CompilerRunner.CompileLibrary(Source);
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "visitor-dispatch.scs");
        var assembly = Assembly.LoadFrom(CompilerRunner.Compile(fixture, library, "Socordia.Base.Mixins", null));

        Assert.Equal("literalcallfallback", CompilerRunner.ProgramGlobals(assembly).GetMethod("run")!.Invoke(null, null));
        Assert.Equal(typeof(void), assembly.GetTypes().Single(type => type.Name == "Marker").GetMethod("Accept")!.ReturnType);
    }

    [Theory]
    [InlineData("class Printer { } implement Printer { func Visit(node: i32) -> string { return \"unrelated\"; } }", "No matching member 'Visit'")]
    [InlineData("class Printer { } implement Printer { private func Visit(node: LiteralNode) -> string { return \"hidden\"; } }", "SOC039")]
    public void InvalidVisitor_ReportsACompileError(string visitor, string diagnostic)
    {
        var fixture = Path.GetTempFileName();
        try
        {
            var source = Path.ChangeExtension(fixture, ".scs");
            File.Move(fixture, source);
            fixture = source;
            File.WriteAllText(fixture, $$"""
                import Socordia.Base.Mixins;
                class LiteralNode includes VisitorDispatch<Printer, string> { }
                {{visitor}}
                func main() { }
                """);
            var error = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([Source, fixture]));
            Assert.Contains(diagnostic, error.Message);
        }
        finally
        {
            File.Delete(fixture);
        }
    }
}
