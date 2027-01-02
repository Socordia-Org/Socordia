using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Mixins;
using Xunit;

namespace CompilerCompatibility.Tests;

public class ProxyMixinTests
{
    private static readonly Lazy<System.Reflection.Assembly> Compiled = new(() => System.Reflection.Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "proxy.scs"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "Proxy.scs")
        ], "--root-namespace", "ProxyMixinTestOut", "--output-type", "Library")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static (Type Contract, object Real, object Wrapper) Create()
    {
        var real = Activator.CreateInstance(Named("Real"))!;
        return (Named("ICounter"), real, Activator.CreateInstance(Named("Wrapper"), real)!);
    }

    private static IEnumerable<FunctionDefinition> GeneratedFunctions(CompilationUnit unit) =>
        unit.Declarations.ThisAndDescendents.OfType<FunctionDefinition>()
            .Where(function => function.Parent is not InterfaceDeclaration);

    [Fact]
    public void Proxy_ForwardsMethodsAndKeepsHostOverrides()
    {
        var (contract, real, wrapper) = Create();

        Assert.Equal(5, contract.GetMethod("Add")!.Invoke(wrapper, [2, 3]));
        Assert.Equal(99, contract.GetMethod("Skip")!.Invoke(wrapper, null));

        contract.GetMethod("Ping")!.Invoke(wrapper, null);
        var pings = real.GetType().GetField("Pings", System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Assert.Equal(1, pings.GetValue(real));
    }

    [Fact]
    public void Proxy_ForwardsProperties()
    {
        var (contract, real, wrapper) = Create();

        contract.GetProperty("Name")!.SetValue(wrapper, 42);

        Assert.Equal(42, contract.GetProperty("Name")!.GetValue(real));
        Assert.Equal(7, contract.GetProperty("Ready")!.GetValue(wrapper));
        Assert.False(contract.GetProperty("Ready")!.CanWrite);
    }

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
        var proxy = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "Socordia.Base", "Mixins", "Proxy.scs"));
        var unit = CompilationUnit.FromText("proxy.scs", proxy + """

            delegate Changed(value: i32) -> none;

            interface IRepository
            {
                func Find(id: i32) -> i32;
                func Count() -> i32;
                prop Name: i32 { get; set; }
                event Changed: Changed;
            }

            class Store includes Proxy<IRepository>(Inner)
            {
                let Inner: IRepository;
                constructor(inner: IRepository)
                {
                    Inner = inner;
                }
            }
            """);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.Empty(unit.Messages);
        Assert.DoesNotContain(unit.Messages, message => message.Text.Contains("Unknown compile-time"));
        Assert.Contains("Find", expander.ScriptMethodNamesFor("IRepository"));
        Assert.Contains("Count", expander.ScriptMethodNamesFor("IRepository"));
        Assert.Contains("Changed", expander.ScriptEventNamesFor("IRepository"));
        Assert.Contains(GeneratedFunctions(unit), function =>
            function.Signature.Name.Name == "Find");
        Assert.Contains(GeneratedFunctions(unit), function =>
            function.Signature.Name.Name == "Count");
        Assert.Contains(unit.Declarations.ThisAndDescendents.OfType<PropertyDeclaration>(), property =>
            property.Name == "Name");
        Assert.Contains(unit.Declarations.ThisAndDescendents.OfType<EventDeclaration>(), @event =>
            @event.Name == "Changed");
    }

    [Fact]
    public void ProxyReflection_UsesTheWrittenInterfaceTypeArgument()
    {
        var proxy = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "Socordia.Base", "Mixins", "Proxy.scs"));
        var unit = CompilationUnit.FromText("proxy-second-interface.scs", proxy + """

            interface IClock
            {
                func Read(offset: i32, scale: i32) -> i32;
                prop Ready: bool { get; }
            }

            class ClockProxy includes Proxy<IClock>(Inner)
            {
                let Inner: IClock;
            }
            """);

        var expander = new MixinExpander(unit.Messages);
        expander.Collect(unit);
        expander.Expand(unit);

        Assert.DoesNotContain(unit.Messages, message => message.Text.Contains("Unknown compile-time"));
        Assert.Contains(GeneratedFunctions(unit), function =>
            function.Signature.Name.Name == "Read"
            && function.Signature.Parameters.Count() == 2);
        Assert.Contains(unit.Declarations.ThisAndDescendents.OfType<PropertyDeclaration>(), property =>
            property.Name == "Ready");
    }
}
