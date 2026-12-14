using System.Reflection;
using Socordia.Core.CompilerService.Templates;
using Xunit;

namespace CompilerCompatibility.Tests;

// Socordia.Base, Socordia.Base.Units, Socordia.Base.Macros and Socordia.Base.Mixins are imported by default, so a
// program that references the base library uses its units, macros and mixins without an `import` or a
// --reference-namespace.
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

    // The base library carries the squared and cubed units of the length units, and the rules between them.
    [Fact]
    public void BaseAreaUnit_IsUsableWithoutImport()
    {
        var program = Source("func main() { let a = 12<km²>; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // Adding one square metre to one square centimetre needs the rule of the base library: without it the two
    // units are different types and the addition is an error.
    [Fact]
    public void BaseAreaUnit_ConvertsWithItsRule()
    {
        var program = Source("func main() { let a = 1<m²>; let b = 1<cm²>; let mixed = a + b; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void BaseVolumeUnit_IsUsableWithoutImport()
    {
        var program = Source("func main() { let v = 3<dm³>; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // The astronomical lengths are length units, so they are usable like the others.
    [Fact]
    public void BaseLightYear_IsUsableWithoutImport()
    {
        var program = Source("func main() { let d = 2<ly>; let e = 3<pc>; }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // Parsec and kilometre have no rule of their own: the conversion runs parsec -> metre -> kilometre, which is the
    // transitive search over the rules of the base library.
    [Fact]
    public void BaseParsec_ConvertsTransitivelyToKilometres()
    {
        var program = Source("func main() { let near = 1<pc>; let close = 1<km>; let sum = near + close; }");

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

    // `assert` takes a message but declares a default for it, so a check without a message compiles.
    [Fact]
    public void BaseMacro_WithADefaultArgument_IsUsable()
    {
        var program = Source("func check(value: i32) { #assert(value == 1); }\nfunc main() { }");

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        Assert.True(File.Exists(dll));
    }

    // The mixins of the base library travel as the templates their types carry, so a program that references the
    // library includes them without compiling the library's sources again — and without an `import`, because the
    // mixin module is imported by default like the other modules of the library.
    [Fact]
    public void BaseMixin_IsUsableThroughTheReference()
    {
        var program = Source("""
            public class Point includes Equality, Hashing, Comparable, Copy
            {
                let X: i32;
                let Y: i32;
            }

            func main() { }
            """);

        var dll = CompilerRunner.CompileWith([program], "--reference", BaseLibrary.Value);

        // A separate load context, so the identity of the output does not clash with another test's output.
        var context = new System.Runtime.Loader.AssemblyLoadContext($"mixins-{Guid.NewGuid():N}", isCollectible: true);
        var point = context.LoadFromAssemblyPath(dll).GetTypes().Single(type => type.Name == "Point");

        Assert.Contains("Equals", point.GetMethods().Select(method => method.Name));
        Assert.Contains("GetHashCode", point.GetMethods().Select(method => method.Name));
        Assert.Contains("CompareTo", point.GetMethods().Select(method => method.Name));
        Assert.Contains("Copy", point.GetMethods().Select(method => method.Name));
    }

    // Every mixin of the library carries a template, so a consumer has no need of the declaration's source.
    [Fact]
    public void BaseLibrary_EveryMixinCarriesATemplate()
    {
        var mixins = Assembly.LoadFrom(BaseLibrary.Value).GetTypes()
            .Where(type => type.GetCustomAttributesData()
                .Any(data => data.AttributeType.Name == "MixinAttribute"))
            .ToList();

        Assert.NotEmpty(mixins);

        foreach (var mixin in mixins)
        {
            var describe = mixin.GetMethod("Describe", BindingFlags.Public | BindingFlags.Static);

            var template = Assert.IsType<MixinTemplate>(describe?.Invoke(null, null));

            Assert.Equal(mixin.Name, template.Name);
        }
    }

    [Fact]
    public void BaseLibrary_StoresOnlyMacroDeclarations()
    {
        var source = SocordiaC.MacroLibReader.Read(BaseLibrary.Value);

        Assert.NotNull(source);
        Assert.Contains("macro unless", source);
        Assert.Contains("@BuiltIn(\"defer\")", source);

        // A mixin travels as the type its declaration compiles to, so the attribute holds no source of it.
        Assert.DoesNotContain("mixin Equality", source);

        // Everything else of the library is compiled already, so it is not stored again.
        Assert.DoesNotContain("unit km", source);
        Assert.DoesNotContain("rules for", source);
        Assert.DoesNotContain("public class", source);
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
