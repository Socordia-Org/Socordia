using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Mixins.Templates.Syntax;
using Socordia.CodeAnalysis.Parsing;
using Xunit;

namespace CompilerCompatibility.Tests;

// A node of the syntax tree is described by its kind, properties and children, so the code of a mixin can be held as a
// graph and built again without any source text.
public class SyntaxGraphTests
{
    private static readonly string MixinDirectory = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins"));

    public static IEnumerable<object[]> BaseMixins() =>
        Directory.GetFiles(MixinDirectory, "*.scs").Select(file => new object[] { Path.GetFileName(file) });

    [Theory]
    [MemberData(nameof(BaseMixins))]
    public void MixinDeclaration_SurvivesTheGraph(string fileName)
    {
        var path = Path.Combine(MixinDirectory, fileName);
        var unit = CompilationUnit.FromText(path, File.ReadAllText(path));
        var mixin = Assert.Single(unit.Declarations.Children.OfType<MixinDeclaration>());

        var graph = SyntaxEncoder.Encode(mixin);
        var rebuilt = SyntaxDecoder.Decode(graph);

        Assert.IsType<MixinDeclaration>(rebuilt);
        Assert.Equal(graph, SyntaxEncoder.Encode(rebuilt), new GraphComparer());
    }

    [Fact]
    public void RebuiltNode_ReadsItsPropertiesWithTheirTypes()
    {
        var path = Path.Combine(MixinDirectory, "Comparable.scs");
        var unit = CompilationUnit.FromText(path, File.ReadAllText(path));
        var mixin = Assert.Single(unit.Declarations.Children.OfType<MixinDeclaration>());

        var rebuilt = (MixinDeclaration)SyntaxDecoder.Decode(SyntaxEncoder.Encode(mixin));

        Assert.Equal("Comparable", rebuilt.Name);
        Assert.Equal(mixin.TargetKinds, rebuilt.TargetKinds);
        Assert.Equal(mixin.Implementations.Select(type => type.ToString()),
            rebuilt.Implementations.Select(type => type.ToString()));
        Assert.Equal(mixin.Members.Count(), rebuilt.Members.Count());
    }

    // Records compare their lists by reference, so the graph is compared by its parts.
    private sealed class GraphComparer : IEqualityComparer<TemplateSyntax>
    {
        public bool Equals(TemplateSyntax? x, TemplateSyntax? y) => Describe(x) == Describe(y);

        public int GetHashCode(TemplateSyntax obj) => Describe(obj).GetHashCode();

        private static string Describe(TemplateSyntax? node) => node is null
            ? "null"
            : $"{node.Kind}[{string.Join(",", node.Properties.Select(pair => $"{pair.Key}={Describe(pair.Value)}"))}]" +
              $"({string.Join(",", node.Children.Select(Describe))})";

        private static string Describe(SyntaxValue value) => value switch
        {
            PrimitiveValue primitive => $"{primitive.Value?.GetType().Name}:{primitive.Value}",
            EnumValue enumValue => $"{enumValue.EnumType}.{enumValue.Member}",
            NodeValue node => Describe(node.Node),
            ListValue list => $"{list.ElementType}<{string.Join(",", list.Items.Select(Describe))}>",
            _ => value.ToString() ?? string.Empty
        };
    }
}
