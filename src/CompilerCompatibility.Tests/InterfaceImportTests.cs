using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// An interface of a referenced library is found through `import` when it is named in the interface list of a class,
// even without passing the library's namespace on the command line.
public class InterfaceImportTests
{
    [Fact]
    public void InterfaceOfReferencedLibrary_IsFoundThroughImport()
    {
        var librarySource = Path.Combine(Path.GetTempPath(), $"iflib_{Guid.NewGuid():N}.scs");
        var consumerSource = Path.Combine(Path.GetTempPath(), $"ifconsumer_{Guid.NewGuid():N}.scs");
        var libraryNamespace = $"IfLib{Guid.NewGuid():N}";

        try
        {
            File.WriteAllText(librarySource, """
                public interface IMarker
                {
                }
                """);

            File.WriteAllText(consumerSource, $$"""
                import {{libraryNamespace}};

                public class Marked : IMarker
                {
                }

                func main() { }
                """);

            var library = CompilerRunner.CompileLibrary(librarySource, libraryNamespace);
            var dll = CompilerRunner.CompileWith([consumerSource], "--reference", library,
                "--root-namespace", $"IfConsumer{Guid.NewGuid():N}");

            var libraryAssembly = Assembly.LoadFrom(library);
            var consumerAssembly = Assembly.LoadFrom(dll);
            var marked = consumerAssembly.GetTypes().Single(type => type.Name == "Marked");

            Assert.Contains(libraryAssembly.GetTypes().Single(type => type.Name == "IMarker"),
                marked.GetInterfaces());
        }
        finally
        {
            File.Delete(librarySource);
            File.Delete(consumerSource);
        }
    }
}
