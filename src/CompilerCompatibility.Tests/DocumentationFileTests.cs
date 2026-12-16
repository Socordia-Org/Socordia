using System.Xml.Linq;
using Xunit;

namespace CompilerCompatibility.Tests;

// --documentation writes the doc comments to an XML file next to the assembly, with MSBuild member ids.
public class DocumentationFileTests
{
    private const string Source = """
        /// <summary>Adds numbers.</summary>
        func Add(a: i32, b: i32): i32 {
            return a + b;
        }
        func main() { }
        """;

    [Fact]
    public void WithDocumentation_WritesAnXmlFileNamedAfterTheAssembly()
    {
        var sourcePath = WriteSource();
        var output = CompilerRunner.CompileWith([sourcePath], "--documentation", "--root-namespace", "DocOn");

        var xmlPath = Path.ChangeExtension(output, ".xml");
        Assert.True(File.Exists(xmlPath));
    }

    [Fact]
    public void WithoutDocumentation_WritesNoXmlFile()
    {
        var sourcePath = WriteSource();
        var output = CompilerRunner.CompileWith([sourcePath], "--root-namespace", "DocOff");

        Assert.False(File.Exists(Path.ChangeExtension(output, ".xml")));
    }

    [Fact]
    public void Member_CarriesTheSummaryUnderItsMsBuildId()
    {
        var sourcePath = WriteSource();
        var output = CompilerRunner.CompileWith([sourcePath], "--documentation", "--root-namespace", "DocMember");

        var document = XDocument.Load(Path.ChangeExtension(output, ".xml"));
        var member = document.Descendants("member")
            .Single(element => (string?)element.Attribute("name") == "M:DocMember.Add(System.Int32,System.Int32)");

        Assert.Equal("Adds numbers.", member.Element("summary")?.Value);
    }

    private static string WriteSource()
    {
        var path = Path.Combine(Path.GetTempPath(), $"doc_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, Source);
        return path;
    }
}
