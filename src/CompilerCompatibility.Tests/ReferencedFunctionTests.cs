using System.Runtime.Loader;
using Xunit;

namespace CompilerCompatibility.Tests;

// A free function of a referenced library stands in the `Globals` type of the namespace the library was compiled into.
// The consumer asks its own type first, so its function of the same name wins over the one of the library.
public class ReferencedFunctionTests
{
    private static readonly Lazy<string> Library = new(() =>
        CompilerRunner.CompileWith([Source("""
            public func triple(v: i32) -> i32 { return v * 3; }

            public func greet(name: string) -> string { return "Hi " + name; }

            public func withDefault(a: i32, b: i32 = 100) -> i32 { return a + b; }

            public func sum(...values: i32) -> i32 { return values[0] + values[1] + values[2]; }

            public func setFive(out x: i32) { x = 5; }
            """)], "--root-namespace", "Lib", "--output-type", "Library"));

    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }

    // Loads the consumer together with the library, which the loader finds by the identity the library was given.
    private static object? Invoke(string consumer, string method)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ref_{Guid.NewGuid():N}")).FullName;
        File.Copy(Library.Value, Path.Combine(dir, "Lib.dll"));

        var context = new AssemblyLoadContext($"referenced-{Guid.NewGuid():N}", isCollectible: true);
        context.Resolving += (_, name) => name.Name == "Lib"
            ? context.LoadFromAssemblyPath(Path.Combine(dir, "Lib.dll"))
            : null;

        try
        {
            var asm = context.LoadFromAssemblyPath(consumer);
            var globals = asm.GetTypes().Single(type => type.Name == "Globals");

            return globals.GetMethod(method)!.Invoke(null, null);
        }
        finally
        {
            context.Unload();
        }
    }

    private static object? Run(string program, string method) =>
        Invoke(CompilerRunner.Compile(Source(program + "\nfunc main() { }"), Library.Value, "Lib", null), method);

    [Fact]
    public void LibraryFunction_IsCallable()
    {
        Assert.Equal("Hi Ada", Run("""func probe() -> string { return greet("Ada"); }""", "probe"));
    }

    [Fact]
    public void LibraryFunction_UsesTheDeclaredDefault()
    {
        Assert.Equal(105, Run("func probe() -> i32 { return withDefault(5); }", "probe"));
    }

    [Fact]
    public void LibraryFunction_PacksParamsArguments()
    {
        Assert.Equal(6, Run("func probe() -> i32 { return sum(1, 2, 3); }", "probe"));
    }

    [Fact]
    public void LibraryFunction_WritesAnOutArgument()
    {
        Assert.Equal(5, Run("func probe() -> i32 { let x: i32 = 0; setFive(x); return x; }", "probe"));
    }

    // The program's own function hides the one of the library, as a name of the program wins over a name of a library.
    [Fact]
    public void OwnFunction_WinsOverTheLibraryOne()
    {
        var program = """
            func triple(v: i32) -> i32 { return v * 10; }

            func probe() -> i32 { return triple(4); }
            """;

        Assert.Equal(40, Run(program, "probe"));
    }

    // Without the namespace of the library the compiler cannot find its functions.
    [Fact]
    public void LibraryFunction_WithoutReferenceNamespace_IsNotFound()
    {
        var program = Source("""func probe() -> i32 { return triple(4); } func main() { }""");

        var error = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.CompileWith([program], "--reference", Library.Value));

        Assert.Contains("triple", error.Message);
    }
}
