using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Calls, object creation and the statements of block lambdas in an expression tree behave like the compiled code.
public class ExpressionStatementTests
{
    private static readonly Lazy<Type> Globals = new(() =>
        CompilerRunner.ProgramGlobals(Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-statements.scs")],
            "--lang-version", "experimental", "--root-namespace", "ExpressionStatementsOut"))));

    [Theory]
    [InlineData("callsFunction", 12)]
    [InlineData("callsStaticAndInstanceMethods", "4!")]
    [InlineData("invokesDelegate", 36)]
    [InlineData("createsStruct", 34)]
    [InlineData("createsClass", "built")]
    [InlineData("runsBlockWithWhile", 8)]
    [InlineData("runsDoWhileAndRangeFor", 2510)]
    [InlineData("walksArray", 64)]
    [InlineData("throwsFromTree", "negative")]
    [InlineData("quotesNestedLambda", "(x + 1)")]
    [InlineData("widensAndPromotes", 42L)]
    [InlineData("capturesValues", 42)]
    [InlineData("readsParameterInShortForm", 42)]
    [InlineData("walksImmutableArray", 155)]
    [InlineData("comparesWithNone", true)]
    public void Tree_BehavesLikeTheCode(string function, object expected) =>
        Assert.Equal(expected, Globals.Value.GetMethod(function, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null));
}
