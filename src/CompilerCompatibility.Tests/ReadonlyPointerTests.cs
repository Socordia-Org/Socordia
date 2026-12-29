using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `ReadonlyPointer<T>` reads an element through its indexer and through the dereference operator. The two reads of
// the same element agree, and the element is read from the address the pointer was built with.
public class ReadonlyPointerTests
{
    private const string Definitions = """
        module App;

        func fromIndexer() -> i32
        {
            let buffer: i32* = stackalloc i32[4];
            buffer[1] = 7;
            let pointer = ReadonlyPointer<i32>::new(buffer);
            return pointer[1];
        }

        func fromDereference() -> i32
        {
            let buffer: i32* = stackalloc i32[4];
            buffer[0] = 9;
            let pointer = ReadonlyPointer<i32>::new(buffer);
            return *pointer;
        }

        func readThrough(pointer: ReadonlyPointer<i32>) -> i32
        {
            return pointer[0];
        }

        func fromPointer() -> i32
        {
            let buffer: i32* = stackalloc i32[4];
            buffer[0] = 5;
            return readThrough(buffer);
        }

        func main() { }
        """;

    // The base library, compiled once as a reference, the way the other tests that use Socordia.Base reference it.
    private static readonly Lazy<string> BaseLibrary = new(() =>
        CompilerRunner.CompileWith(CompilerRunner.BaseLibrarySources, "--root-namespace", "Socordia.Base",
            "--output-type", "Library"));

    // The base library and the program are loaded into one context of their own. Loading the program into the default
    // context would find a different `Socordia.Base` already loaded there, and the type would fail to load.
    private static Type Globals()
    {
        var source = Path.Combine(Path.GetTempPath(), $"readonly_pointer_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, Definitions);

        var dll = CompilerRunner.CompileWith([source], "--reference", BaseLibrary.Value);

        var context = new System.Runtime.Loader.AssemblyLoadContext($"readonly-{Guid.NewGuid():N}", isCollectible: false);
        context.LoadFromAssemblyPath(BaseLibrary.Value);

        return CompilerRunner.ProgramGlobals(context.LoadFromAssemblyPath(dll));
    }

    [Fact]
    public void Indexer_ReadsTheElementAtTheGivenIndex()
    {
        var result = Globals().GetMethod("fromIndexer", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(7, result);
    }

    [Fact]
    public void ImplicitConversion_FromPointer_ReadsTheElement()
    {
        var result = Globals().GetMethod("fromPointer", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(5, result);
    }

    [Fact]
    public void Dereference_ReadsTheFirstElement()
    {
        var result = Globals().GetMethod("fromDereference", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(9, result);
    }
}
