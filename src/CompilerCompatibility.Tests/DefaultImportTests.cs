using Xunit;

namespace CompilerCompatibility.Tests;

// Socordia.Base, Socordia.Base.Units and Socordia.Base.Macros are imported by default, so a program that references
// the base library uses its units and macros without an `import` or a --reference-namespace.
public class DefaultImportTests
{
    private static readonly Lazy<string> BaseLibrary = new(() =>
        CompilerRunner.CompileWith(CompilerRunner.BaseLibrarySources, "--root-namespace", "Socordia.Base"));

    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void BaseLibrary_Compiles()
    {
        Assert.True(File.Exists(BaseLibrary.Value));
    }

    [Fact]
    public void BaseUnit_IsUsableWithoutImport()
    {
        var program = Source("func main() { let d = 12<km>; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void BaseMacro_IsUsableWithoutImport()
    {
        var program = Source("func main() { #guard(true) { println(\"ok\"); } }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void NoDefaultImports_HidesBaseUnits()
    {
        var program = Source("func main() { let d = 12<km>; }");

        Assert.ThrowsAny<Exception>(() =>
            CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value, "--no-default-imports"));
    }
}
