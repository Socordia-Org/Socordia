using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// aExpression<T>a as a parameter or return type receives an ordinary expression as a tree.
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

    // A lambda inside a short form tree is still experimental, so the default language version reports it.
    [Fact]
    public void ShortForm_NestedLambda_IsReportedInTheDefaultVersion()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "expression-short-nested-lambda.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("expression trees is experimental", ex.Message, StringComparison.Ordinal);
    }

    // A call with another argument count does not take a tree, so the variable is not shared with a tree it never reaches.
    [Fact]
    public void ShortForm_SameNameOtherArity_DoesNotShareTheVariable()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-arity.scs")],
            "--root-namespace", "ExpressionArityOut"));
        Assert.Equal(17, CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("sameNameOtherArity", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
    }

    // anewa without a type names no constructor, so the tree reports it at the call.
    [Fact]
    public void ShortForm_BareNew_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "expression-bare-new.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([fixture], "--lang-version", "experimental"));

        Assert.Contains("needs a type", ex.Message, StringComparison.Ordinal);
    }

    // anew(args)a with a known expected type calls that type's constructor, outside a tree too.
    [Fact]
    public void BareNew_CallsTheConstructorOfTheExpectedType()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "bare-new.scs")],
            "--root-namespace", "BareNewOut"));
        var globals = CompilerRunner.ProgramGlobals(assembly);
        Assert.Equal(12, globals.GetMethod("withArguments", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
        Assert.Equal(0, globals.GetMethod("withoutArguments", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
    }

    // aany? predicatea ends a query with whether some element satisfies the predicate.
    [Fact]
    public void QueryAny_LowersToAnyWithThePredicate()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "query-any.scs")],
            "--root-namespace", "QueryAnyOut"));
        var globals = CompilerRunner.ProgramGlobals(assembly);
        Assert.Equal(true, globals.GetMethod("hasNegative", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
        Assert.Equal(false, globals.GetMethod("hasLarge", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
    }

    // `all?`, `contains?`, `take while`, `skip while` and `collect set` end or shape a query over a sequence.
    [Fact]
    public void QueryQuantifiers_LowerToTheMatchingOperators()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "query-quantifiers.scs")],
            "--root-namespace", "QueryQuantifiersOut"));
        var globals = CompilerRunner.ProgramGlobals(assembly);
        object? Run(string function) => globals.GetMethod(function, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(true, Run("allPositive"));
        Assert.Equal(false, Run("allBig"));
        Assert.Equal(true, Run("holdsTwo"));
        Assert.Equal(false, Run("holdsNine"));
        Assert.Equal(new[] { 1, 2 }, ((System.Collections.Immutable.ImmutableArray<int>)Run("takenWhile")!).ToArray());
        Assert.Equal(new[] { 3, 1 }, ((System.Collections.Immutable.ImmutableArray<int>)Run("skippedWhile")!).ToArray());
        Assert.Equal(3, ((System.Collections.Generic.HashSet<int>)Run("uniqueValues")!).Count);
        var ages = (System.Collections.Generic.Dictionary<string, int>)Run("agesByName")!;
        Assert.Equal(30, ages["Ann"]);
        Assert.Equal(40, ages["Bob"]);
    }
    private static object? Call(string function) =>
        Globals.Value.GetMethod(function, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
}
