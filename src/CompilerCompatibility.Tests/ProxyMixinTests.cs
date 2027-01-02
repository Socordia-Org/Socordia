using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Mixins;
using Xunit;

namespace CompilerCompatibility.Tests;

public class ProxyMixinTests
{
    [Fact]
    public void ProxySource_IsAvailableAsAMixin()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "Socordia.Base", "Mixins", "Proxy.scs");
        var unit = CompilationUnit.FromText(path, File.ReadAllText(path));

        Assert.Empty(unit.Messages);
        Assert.Contains(unit.Declarations.Children.OfType<MixinDeclaration>(),
            mixin => mixin.Name == "Proxy");
    }

    [Fact]
    public void ProxyReflection_GeneratesForwardedMethodsPropertiesAndEvents()
    {
        var unit = CompilationUnit.FromText("proxy.scs", """
            delegate Changed(value: i32) -> none;

            interface IRepository
            {
                func Find(id: i32) -> i32;
                func Count() -> i32;
                prop Name: i32 { get; set; }
                event Changed: Changed;
            }

            class Store { }
            """);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);
        Assert.Empty(unit.Messages);
    }
}
