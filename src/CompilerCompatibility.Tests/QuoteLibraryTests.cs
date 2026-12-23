using System.Reflection;
using Socordia.Core.CompilerService.Templates;
using SocordiaC.Compilation.Mixins;
using Socordia.Core.CompilerService;
using Xunit;

namespace CompilerCompatibility.Tests;

// A mixin of a library that splices quoted fragments is applied from the template of its type, so the fragments have to
// survive the round trip of the template. The consumer gets the same members as a mixin of its own source would give.
public class QuoteLibraryTests
{
    private static readonly Lazy<Assembly> Consumer = new(() =>
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "quote-library.scs"), "QuoteLib");

        return Assembly.LoadFrom(CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "quote-consumer.scs"), library, "QuoteLib",
            "QuoteConsumer"));
    });

    private static Type Named(string name) => Consumer.Value.GetTypes().Single(type => type.Name == name);

    private static string[] MethodNames(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(method => method.Name)
            .ToArray();

    // The splice writes one method per field, named with the prefix of the mixin argument.
    [Fact]
    public void SplicedFragment_IsAppliedFromTheTemplateOfALibrary()
    {
        var names = MethodNames(Named("Point"));

        Assert.Contains("GetA", names);
        Assert.Contains("GetB", names);
    }

    // The quoted body keeps its graph in the template of the library: the template is what a consumer reads, so the
    // graph has to come back with the quote.
    [Fact]
    public void QuotedBody_KeepsItsGraphInTheTemplate()
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "quote-library.scs"), "QuoteGraphLib");

        var mixin = Assembly.LoadFrom(library).GetTypes().Single(type => type.Name == "Answer");
        var describe = mixin.GetMethod(MixinTemplateWriter.DescribeName, BindingFlags.Public | BindingFlags.Static);
        var template = Assert.IsType<MixinTemplate>(describe!.Invoke(null, null));

        var quote = Assert.Single(template.Members.SelectMany(member => member.Body).OfType<QuoteBinding>());
        Assert.NotNull(quote.Graph);
    }

    // The fragment of the second mixin assigns each field of the other value, and the receiver keeps its instance.
    [Fact]
    public void SplicedAssignment_IsAppliedFromTheTemplateOfALibrary()
    {
        Assert.Contains("CopyFrom", MethodNames(Named("Box")));
    }
}
