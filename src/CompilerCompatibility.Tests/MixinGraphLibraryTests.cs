using System.Reflection;
using Socordia.Core.CompilerService.Templates;
using SocordiaC.Compilation.Mixins;
using Xunit;

namespace CompilerCompatibility.Tests;

// The template a library carries holds the syntax of a member as a graph, beside its text, so a consumer builds the
// member from the graph and needs neither the source of the mixin nor a second parse of its text.
public class MixinGraphLibraryTests
{
    private static readonly Lazy<string> Library = new(() => CompilerRunner.CompileLibrary(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "graph-library.scs"), "GraphLib"));

    private static MixinTemplate TemplateOf(string name)
    {
        var type = Assembly.LoadFrom(Library.Value).GetTypes().Single(candidate => candidate.Name == name);
        var describe = type.GetMethod(MixinTemplateWriter.DescribeName, BindingFlags.Public | BindingFlags.Static)!;

        return Assert.IsType<MixinTemplate>(describe.Invoke(null, null));
    }

    private static GraphNode Single(MixinTemplate template) => Assert.Single(template.Members).Graph!;

    [Fact]
    public void Template_CarriesTheGraphOfAMemberWithALoop()
    {
        var graph = Single(TemplateOf("Resettable"));

        Assert.EndsWith("ImplementationDeclaration", graph.Kind);
        Assert.Contains(graph.Children, child => child.Kind.EndsWith("FunctionDefinition", StringComparison.Ordinal));
    }

    [Fact]
    public void Template_KeepsTheFragmentsBesideTheGraph()
    {
        var member = Assert.Single(TemplateOf("Resettable").Members);

        Assert.Contains(member.Body, fragment => fragment is MemberLoop { Kind: MixinMemberKind.Field });
    }

    [Fact]
    public void Template_KeepsPropertyLoopFragmentsBesideTheGraph()
    {
        var member = Assert.Single(TemplateOf("PropertyResettable").Members);

        Assert.NotNull(member.Graph);

        var loop = Assert.Single(Descendants(member.Body),
            fragment => fragment is MemberLoop { Kind: MixinMemberKind.Property });
        Assert.Contains(((MemberLoop)loop).Body,
            fragment => fragment is MemberName { Kind: MixinMemberKind.Property });
    }

    private static IEnumerable<Fragment> Descendants(IEnumerable<Fragment> body) =>
        body.SelectMany(fragment => new[] { fragment }.Concat(fragment switch
        {
            MemberLoop loop => Descendants(loop.Body),
            _ => []
        }));

    // The `where` clauses of a generic mixin travel in the template and are read back by the consumer.
    [Fact]
    public void Template_CarriesTheGenericConstraints()
    {
        var template = TemplateOf("Constrained");

        Assert.Equal("T : class", Assert.Single(template.GenericConstraints));
        Assert.Contains("where T : class", template.ToSource(), StringComparison.Ordinal);
    }

    // The graph of a `$rule` travels too: the member graph of a `$code` placeholder needs it to be built without text.
    [Fact]
    public void Template_CarriesTheGraphOfARule()
    {
        var template = TemplateOf("Printed");
        var rule = Assert.Single(template.Rules);

        Assert.NotNull(Assert.Single(template.Members).Graph);
        Assert.NotNull(rule.Graph);
        Assert.Contains(Descendants(rule.Graph!), node => node.Kind.EndsWith("Placeholder", StringComparison.Ordinal));
    }

    // A string that names `SELF` is a node of its own, so it travels in the graph as parts and not as text to parse.
    [Fact]
    public void Template_CarriesTheGraphOfAPlaceholderInAString()
    {
        var graph = Single(TemplateOf("Labelled"));

        Assert.Contains(Descendants(graph), node => node.Kind == "MixinString");
    }

    private static IEnumerable<GraphNode> Descendants(GraphNode node) =>
        node.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));

    [Fact]
    public void Template_KeepsTheTypeOfAValue()
    {
        var graph = Single(TemplateOf("Resettable"));

        var literal = Descendants(graph).First(node => node.Kind.EndsWith("LiteralNode", StringComparison.Ordinal));
        var value = Assert.IsType<GraphPrimitive>(Assert.Single(literal.Properties, property => property.Key == "Value").Value);

        // The literal `0` is an i32, which the consumer reads back as an i32 and not as a string.
        Assert.Equal(typeof(int).FullName, value.Type);
        Assert.Equal("0", value.Text);
    }

    // The consumer has the template only. The members come from the graph for the loop and the parameter, from the
    // text for the string, and all of them work.
    [Fact]
    public void Consumer_BuildsTheMembersOfTheLibrary()
    {
        var consumer = CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "graph-consumer.scs"), Library.Value, "GraphLib",
            "GraphConsumer");

        var counter = Assembly.LoadFrom(consumer).GetTypes().Single(type => type.Name == "Counter");
        var instance = Activator.CreateInstance(counter, 4, 5)!;

        Assert.Equal("45", counter.GetMethod("Print")!.Invoke(instance, null));

        counter.GetMethod("Reset")!.Invoke(instance, null);

        Assert.Equal(0, counter.GetProperty("A")?.GetValue(instance) ?? counter.GetField("A")?.GetValue(instance));
        Assert.Equal(0, counter.GetProperty("B")?.GetValue(instance) ?? counter.GetField("B")?.GetValue(instance));
        Assert.Equal(21, counter.GetMethod("Scale")!.Invoke(instance, [7]));
        Assert.Equal(0L, counter.GetMethod("Make")!.Invoke(instance, null));
        Assert.Equal("Counter", counter.GetMethod("Label")!.Invoke(instance, null));
        Assert.Equal("ok", counter.GetMethod("Identity")!.Invoke(instance, ["ok"]));

        var holderType = Assembly.LoadFrom(consumer).GetTypes().Single(type => type.Name == "Holder");
        var holder = Activator.CreateInstance(holderType)!;

        holderType.GetMethod("set_A", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(holder, [5]);
        holderType.GetMethod("set_B", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(holder, [7]);
        holderType.GetMethod("ResetProperties", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(holder, null);

        Assert.Equal(0, holderType.GetMethod("get_A", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(holder, null));
        Assert.Equal(0, holderType.GetMethod("get_B", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(holder, null));
    }
}
