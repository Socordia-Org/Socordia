using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `value |> f(args)` is `f(value, args)`, so a chain reads in the order its steps run.
public class PipelineOperatorTests
{
    private static readonly Lazy<Assembly> Pipeline = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith(
        [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "pipeline-operator.scs")],
        "--root-namespace", "PipelineOut")));

    private static object? Call(Assembly assembly, string name) =>
        CompilerRunner.ProgramGlobals(assembly).GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void Chain_PassesEachResultAsTheFirstArgument()
    {
        // `trim` returns its argument, so the input keeps its seven characters, and parse multiplies the length by 10.
        Assert.Equal(70, Call(Pipeline.Value, "chained"));
    }

    [Fact]
    public void Chain_MatchesTheNestedCallsItLowersTo()
    {
        Assert.Equal(Call(Pipeline.Value, "nestedEquivalent"), Call(Pipeline.Value, "chained"));
    }

    [Fact]
    public void ParenthesizedNesting_MatchesTheChain()
    {
        Assert.Equal(Call(Pipeline.Value, "chained"), Call(Pipeline.Value, "parenthesized"));
    }

    [Fact]
    public void Chain_WithAMethodCall_PassesTheValueToTheMethod()
    {
        Assert.Equal(13, Call(Pipeline.Value, "mixed"));
    }

    [Fact]
    public void LeftSideOfAWrongType_IsReportedAsACallError()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "pipeline-type-mismatch.scs")));

        Assert.Contains("No matching overload of 'trim'", ex.Message, StringComparison.Ordinal);
    }
}
