using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class TryIndexMixinTests
{
    private static readonly Lazy<Type> Globals = new(() =>
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "try-index.scs");
        var dll = CompilerRunner.CompileWith([source, .. CompilerRunner.BaseMixinSources]);
        return CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));
    });

    [Theory]
    [InlineData("valid")]
    [InlineData("negative")]
    [InlineData("outOfRange")]
    [InlineData("empty")]
    [InlineData("inferred")]
    [InlineData("mutable")]
    [InlineData("composed")]
    [InlineData("indexed")]
    public void TryGetHandlesArrayBoundsAndComposition(string functionName)
    {
        var method = Globals.Value.GetMethod(functionName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.True((bool)method.Invoke(null, null)!);
    }

    [Fact]
    public void TryIndexRejectsMissingBackingField()
    {
        var error = Assert.Throws<InvalidOperationException>(() => CompileInvalid("class Missing includes TryIndex<i32>(Items) { }"));
        Assert.Contains("was not found", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryIndexRejectsIncompatibleBackingField()
    {
        var error = Assert.Throws<InvalidOperationException>(() => CompileInvalid("class Wrong includes TryIndex<i32>(Items) { let Items: string; }"));
        Assert.Contains("must be an array", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryIndexRejectsGeneratedMemberCollision()
    {
        var error = Assert.Throws<InvalidOperationException>(() => CompileInvalid("class Collision includes TryIndex<i32>(Items) { let Items: i32[]; func TryGet(index: i32) -> Option<i32> { return Option<i32>::None(); } }"));
        Assert.Contains("TryGet", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static string CompileInvalid(string declaration)
    {
        var path = Path.Combine(Path.GetTempPath(), $"try_index_invalid_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, $"import Socordia.Base.Values;\nimport Socordia.Base.Mixins;\n{declaration}\nfunc main() {{ }}");
        try
        {
            return CompilerRunner.CompileWith([path, .. CompilerRunner.BaseMixinSources]);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
