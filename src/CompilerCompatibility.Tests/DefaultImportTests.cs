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
    public void BaseLibrary_StoresOnlyMacroDeclarations()
    {
        var source = SocordiaC.MacroLibReader.Read(BaseLibrary.Value);

        Assert.NotNull(source);
        Assert.Contains("macro unless", source);
        Assert.Contains("@BuiltIn(\"defer\")", source);
        Assert.DoesNotContain("unit km", source);
        Assert.DoesNotContain("rules for", source);
    }

    [Fact]
    public void ReferencedLibrary_IsNotLockedAfterReadingMacros()
    {
        var copy = Path.Combine(Path.GetTempPath(), $"base_{Guid.NewGuid():N}.dll");
        File.Copy(BaseLibrary.Value, copy);
        var program = Source("func main() { #guard(true) { println(\"ok\"); } }");

        CompilerRunner.CompileWith([program], "--reference", copy);
        _ = SocordiaC.MacroLibReader.Read(copy);

        File.Delete(copy);
        Assert.False(File.Exists(copy));
    }

    [Fact]
    public void TypeAlias_ResolvesInVariableDeclaration()
    {
        var program = Source("using g as f64;\nfunc main() { let m: g = 2.5; }");

        var dll = CompilerRunner.CompileWith([program]);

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
