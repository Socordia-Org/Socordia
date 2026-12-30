using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `Expression<T>` as a parameter or return type receives an ordinary expression as a tree.
public class ExpressionShortFormTests
{
    private static readonly Lazy<Type> Globals = new(() =>
        CompilerRunner.ProgramGlobals(Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-short-form.scs")],
            "--lang-version", "experimental", "--root-namespace", "ExpressionShortFormOut"))));

    [Theory]
    [InlineData("addition", "True")]
    [InlineData("parameterInArgument", 42)]
    [InlineData("plainOverloadWins", "value")]
    [InlineData("lambdaSelectsTheTree", "tree")]
    [InlineData("builtTreePassesThrough", 5)]
    [InlineData("returnedTree", 7)]
    [InlineData("literalArgument", 9)]
    [InlineData("mutableVariableIsBound", 105)]
    [InlineData("membersTakeTrees", "(1 + 2)(3 * 4)(5 - 1)")]
    [InlineData("treeInsideTree", 6)]
    public void ShortForm_PassesTheExpressionAsATree(string function, object expected) =>
        Assert.Equal(expected, Call(function));

    [Fact]
    public void ShortForm_DoesNotEvaluateTheCallInTheArgument() =>
        Assert.Contains("next()", (string)Call("callIsNotEvaluated")!, StringComparison.Ordinal);

    // The short form needs no experimental language version: the default compiles and runs it.
    [Fact]
    public void ShortForm_CompilesInTheDefaultLanguageVersion()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-short-stable.scs")],
            "--root-namespace", "ExpressionShortStableOut"));
        Assert.Equal(12, CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("stableShortForm", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
    }

    private static object? Call(string function) =>
        Globals.Value.GetMethod(function, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
}
