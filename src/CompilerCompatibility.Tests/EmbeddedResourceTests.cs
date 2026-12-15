using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Resources given to the compiler are embedded in the output assembly, and the program reads them
// through the standard .NET reflection API.
public class EmbeddedResourceTests
{
    [Fact]
    public void CommandLineResource_IsEmbeddedAndReadableByTheProgram()
    {
        var resource = Path.Combine(Path.GetTempPath(), $"res_{Guid.NewGuid():N}.txt");
        File.WriteAllText(resource, "embedded-content");
        try
        {
            var dll = CompilerRunner.CompileWith([
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "embedded-resource.scs")
            ], "--root-namespace", $"ResOut{Guid.NewGuid():N}", "--resource", resource);
            var asm = Assembly.LoadFrom(dll);

            var name = Path.GetFileName(resource);
            Assert.Contains(name, asm.GetManifestResourceNames());

            var globals = asm.GetTypes().Single(type => type.Name == "Globals");
            var content = globals.GetMethod("readResource")!.Invoke(null, [name]);

            Assert.Equal("embedded-content", content);
        }
        finally
        {
            File.Delete(resource);
        }
    }
}
