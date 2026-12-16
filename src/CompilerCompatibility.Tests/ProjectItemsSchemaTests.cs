using System.Xml.Linq;
using Xunit;

namespace CompilerCompatibility.Tests;

// The project system schema must know the custom item types the SDK consumes, so an IDE can add and display them.
public class ProjectItemsSchemaTests
{
    private static XDocument LoadSchema()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "Socordia.Build.Tasks", "Core", "Rules", "Socordia.ProjectItemsSchema.xaml"));

        return XDocument.Load(path);
    }

    [Fact]
    public void ProjectItemsSchema_DeclaresSocordiaAnalyzerItem()
    {
        var schema = LoadSchema();

        var itemTypes = schema.Descendants()
            .Where(element => element.Name.LocalName == "ItemType")
            .Select(element => (string?)element.Attribute("Name"))
            .ToList();

        Assert.Contains("SocordiaAnalyzer", itemTypes);
        Assert.Contains("Compile", itemTypes);
    }
}
