using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Mixins;
using Socordia.CodeAnalysis.Mixins.Templates;
using Socordia.CodeAnalysis.Mixins.Templates.Syntax;
using Socordia.CodeAnalysis.Parsing;
using Xunit;
using Xunit.Abstractions;

namespace CompilerCompatibility.Tests;

// Diagnostic: the declaration of a mixin and the same mixin rendered from its model must give the same members.
public class MixinRenderDiffTests(ITestOutputHelper output)
{
    private static readonly string MixinDirectory = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins"));

    [Theory]
    [InlineData("Serialize.scs")]
    [InlineData("Deserialize.scs")]
    [InlineData("Packable.scs")]
    [InlineData("DebugPrint.scs")]
    public void RenderedMembers_MatchTheDeclaration(string fileName)
    {
        var path = Path.Combine(MixinDirectory, fileName);
        var text = File.ReadAllText(path);
        var unit = CompilationUnit.FromText(path, text);
        var mixin = Assert.Single(unit.Declarations.Children.OfType<MixinDeclaration>());

        // The description of the mixin becomes the doc of each generated member, which the declaration does not have.
        mixin.DocComment = null!;
        var model = MixinTemplateModelBuilder.FromDeclaration(mixin, text);
        var rendered = CompilationUnit.FromText("rendered.scs", MixinTemplateRenderer.ToSource(model));
        var again = Assert.Single(rendered.Declarations.Children.OfType<MixinDeclaration>());

        var expected = mixin.Members.Where(member => member is not EmptyNode).ToList();
        var actual = again.Members.Where(member => member is not EmptyNode).ToList();

        output.WriteLine($"{fileName}: declaration {expected.Count} members, rendered {actual.Count} members");

        Assert.Equal(expected.Count, actual.Count);

        for (var index = 0; index < expected.Count; index++)
        {
            var difference = SyntaxTreeDiff.FirstDifference(SyntaxEncoder.Encode(expected[index]),
                SyntaxEncoder.Encode(actual[index]));

            Assert.True(difference is null, $"member {index} of {fileName}: {difference}");
        }
    }
}
