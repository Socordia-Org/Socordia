using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `StagedBuilder` builds a type in stages, so `Build` exists only once the required values are set.
public class StagedBuilderMixinTests
{
    private static Assembly Compile(string source)
    {
        var path = Path.Combine(Path.GetTempPath(), $"staged_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, source + "\nfunc main() { }");
        var mixins = new[] { "StagedBuilder.scs", "Constructor.scs" }
            .Select(name => CompilerRunner.BaseMixinSources.Single(file => Path.GetFileName(file) == name));

        return Assembly.LoadFrom(CompilerRunner.CompileWith([path, .. mixins]));
    }

    private static object? Run(Assembly assembly, string name) =>
        CompilerRunner.ProgramGlobals(assembly).GetMethod(name)!.Invoke(null, null);

    private static string CompileError(string source) => Assert.ThrowsAny<Exception>(() => Compile(source)).Message;

    private const string Export = """
        public class Export includes StagedBuilder(Input, Format) {
            let Input: string;
            let Format: string;
            let Copies: i32;
        }
        """;

    private static List<string> Methods(Assembly assembly, string stage) =>
        assembly.GetTypes().Single(type => type.Name == stage)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(method => method.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void EveryStage_OffersOnlyItsOwnStep()
    {
        var assembly = Compile(Export);

        Assert.Equal(["WithInput"], Methods(assembly, "Builder"));
        Assert.Equal(["WithFormat"], Methods(assembly, "FormatStage"));
        Assert.Equal(["Build", "WithCopies"], Methods(assembly, "ReadyStage"));
    }

    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    public void KeptStages_CanBeBranched(string kind)
    {
        var assembly = Compile($$"""
            public {{kind}} Export includes StagedBuilder(Input, Format) {
                let Input: string;
                let Format: string;
                let Copies: i32;
            }

            public func run() -> string {
                let inputSet = Export.Builder::new().WithInput("report");
                let pdf = inputSet.WithFormat("pdf");
                let html = inputSet.WithFormat("html").WithCopies(2);
                let more = pdf.WithCopies(3);
                let a = pdf.Build();
                let b = html.Build();
                let c = more.Build();
                return a.Input + a.Format + a.Copies.ToString() + b.Format + b.Copies.ToString() + c.Copies.ToString();
            }
            """);

        Assert.Equal("reportpdf0html23", Run(assembly, "run"));
    }

    [Fact]
    public void AnUnsetOptionalMember_GetsTheDefault_NotItsInitializer()
    {
        var assembly = Compile("""
            public class Job includes StagedBuilder(Name) { let Name: string; let Copies: i32 = 7; }
            public func run() -> i32 { return Job.Builder::new().WithName("a").Build().Copies; }
            """);

        Assert.Equal(0, Run(assembly, "run"));
    }

    [Fact]
    public void WithoutRequiredMembers_TheFirstStageBuilds()
    {
        var assembly = Compile("""
            public class Point includes StagedBuilder { let X: i32; let Y: i32; }
            public func run() -> i32 {
                let point = Point.Builder::new().WithY(2).Build();
                return point.X * 10 + point.Y;
            }
            """);

        Assert.Equal(2, Run(assembly, "run"));
    }

    [Theory]
    [InlineData("Export.Builder::new().Build()")]
    [InlineData("Export.Builder::new().WithFormat(\"pdf\")")]
    [InlineData("Export.Builder::new().WithInput(\"a\").Build()")]
    public void AStepOutOfOrder_DoesNotCompile(string expression) =>
        CompileError(Export + $"\npublic func run() {{ let x = {expression}; }}");

    [Theory]
    [InlineData("includes StagedBuilder(Nmae) { let Name: string; }", "has no member 'Nmae'")]
    [InlineData("includes StagedBuilder(Name, Name) { let Name: string; }", "required more than once")]
    [InlineData("includes StagedBuilder(Name) { let Name: string; public class Builder { } }", "already has a member")]
    public void WrongSelectionsAndCollisions_AreReported(string declaration, string expected) =>
        Assert.Contains(expected, CompileError($"public class Product {declaration}"));
}