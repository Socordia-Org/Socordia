using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `MemberNames` gives a type a nested class with the names of its members as strings.
public class MemberNamesMixinTests
{
    private static string Mixin =>
        CompilerRunner.BaseMixinSources.Single(file => Path.GetFileName(file) == "MemberNames.scs");

    private static string Write(string source)
    {
        var path = Path.Combine(Path.GetTempPath(), $"names_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, source);
        return path;
    }

    private static Assembly Compile(string source) =>
        Assembly.LoadFrom(CompilerRunner.CompileWith([Write(source + "\nfunc main() { }"), Mixin]));

    private static string CompileError(string source) => Assert.ThrowsAny<Exception>(() => Compile(source)).Message;

    private static List<string> NamesOf(Assembly assembly, string type) =>
        assembly.GetTypes().Single(candidate => candidate.Name == type).GetNestedType("MemberNames")!
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.Name != "All")
            .Select(property =>
            {
                Assert.False(property.CanWrite);
                Assert.Equal(property.Name, property.GetValue(null));
                return property.Name;
            })
            .Order(StringComparer.Ordinal)
            .ToList();

    [Theory]
    [InlineData("class", "", "Label,Name,Price")]
    [InlineData("struct", "", "Label,Name,Price")]
    [InlineData("class", "(Name, Price)", "Name,Price")]
    [InlineData("class", "(Label)", "Label")]
    public void Members_AreListedOrFiltered(string kind, string arguments, string expected)
    {
        var assembly = Compile($$"""
            public {{kind}} Product includes MemberNames{{arguments}} {
                let Name: string;
                let Price: i32;
                prop Label: string => "x";
                private let secret: i32;
                static let Shared: i32 = 1;
            }
            """);

        Assert.Equal(expected, string.Join(',', NamesOf(assembly, "Product")));
    }

    [Fact]
    public void Names_AreReadFromCode()
    {
        var assembly = Compile("""
            public class Product includes MemberNames { let Name: string; let Price: i32; }
            public func header() -> string { return Product.MemberNames::Price; }
            """);

        Assert.Equal("Price", CompilerRunner.ProgramGlobals(assembly).GetMethod("header")!.Invoke(null, null));
    }

    [Theory]
    [InlineData("", "Name,Price,Stock")]
    [InlineData("(Stock, Name)", "Stock,Name")]
    public void All_HoldsTheNamesInOrder(string arguments, string expected)
    {
        var assembly = Compile($$"""
            public class Product includes MemberNames{{arguments}} { let Name: string; let Price: i32; let Stock: i32; }
            public func all() -> string[] { return Product.MemberNames::All; }
            """);

        var all = (IEnumerable<string>)CompilerRunner.ProgramGlobals(assembly).GetMethod("all")!.Invoke(null, null)!;

        Assert.Equal(expected, string.Join(',', all));
    }

    [Fact]
    public void AMemberNamedAll_IsReported() =>
        Assert.Contains("collides with", CompileError("public class Product includes MemberNames { let All: string; }"));
    [Fact]
    public void Names_CannotBeAssigned() =>
        CompileError("""
            public class Product includes MemberNames { let Name: string; }
            public func change() { Product.MemberNames::Name = "x"; }
            """);

    [Fact]
    public void AnotherNestedClass_KeepsTheGroup()
    {
        var assembly = Compile("public class Product includes MemberNames { let Name: string; public class Inner { } }");

        Assert.Equal(["Name"], NamesOf(assembly, "Product"));
    }

    [Theory]
    [InlineData("includes MemberNames(Nmae) { let Name: string; }", "has no public field or property 'Nmae'")]
    [InlineData("includes MemberNames(Name, Name) { let Name: string; }", "selected more than once")]
    [InlineData("includes MemberNames { let Name: string; public class MemberNames { } }", "already has a member")]
    [InlineData("includes MemberNames { let MemberNames: string; }", "already has a member")]
    public void WrongSelectionsAndCollisions_AreReported(string declaration, string expected) =>
        Assert.Contains(expected, CompileError($"public class Product {declaration}"));

    [Fact]
    public void TheMixinOfALibrary_TakesSeveralArguments()
    {
        var library = CompilerRunner.CompileLibrary(Mixin, "Names");
        var source = Write("""
            import Socordia.Base.Mixins;
            public class Product includes MemberNames(Name, Price) { let Name: string; let Price: i32; let Other: i32; }
            func main() { }
            """);

        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([source], "--reference", library,
            "--root-namespace", "Out" + Guid.NewGuid().ToString("N")));

        Assert.Equal(["Name", "Price"], NamesOf(assembly, "Product"));
    }
}