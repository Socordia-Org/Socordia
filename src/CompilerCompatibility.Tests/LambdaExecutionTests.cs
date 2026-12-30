using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A lambda is a delegate built from a synthetic static method. Calling the delegate through its variable runs that method.
public class LambdaExecutionTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "lambda.scs"),
            null, null, "LambdaExecutionTestOut")));

    private static object? Call(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void TwoParameterLambda_RunsItsBody()
    {
        Assert.Equal(5, Call("addTwoAndThree"));
    }

    [Fact]
    public void OneParameterLambda_RunsItsBody()
    {
        Assert.Equal(16, Call("squareOfFour"));
    }

    // Without a target type, the delegate type is inferred from the parameter types and the body's result.
    [Fact]
    public void LambdaWithoutTargetType_InfersFunc()
    {
        Assert.Equal(5, Call("inferredFunc"));
    }

    // A call on the value a call returned invokes that value: `make_adder()(2, 3) + 1` binds the call before the `+`.
    [Fact]
    public void CallOfAReturnedDelegate_InvokesIt()
    {
        Assert.Equal(6, Call("callTheResult"));
    }

    // A lambda reads the enclosing variable through its closure, so the body sees the variable's value.
    [Fact]
    public void Closure_ReadsAVariableOfTheEnclosingFunction()
    {
        Assert.Equal(15, Call("addOffset"));
    }

    // A static lambda has no receiver, so it cannot read a variable of the enclosing function.
    [Fact]
    public void StaticLambda_CapturingAVariable_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "lambda-static-capture.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("A static lambda cannot capture the variable 'offset'", ex.Message, StringComparison.Ordinal);
    }

    // A `let` that a lambda reads is shared with it, so a change made by the function after the lambda is created is seen.
    [Fact]
    public void Closure_SeesAVariableChangedAfterCreation()
    {
        Assert.Equal(25, Call("sharedAfterChange"));
    }

    // A block-bodied lambda assigns the outer variable through the shared box, so each call is seen by the function.
    [Fact]
    public void BlockLambda_AssignsTheOuterVariable()
    {
        Assert.Equal(2, Call("counterFromBlockLambda"));
    }

    // A static lambda that captures nothing is an ordinary function value.
    [Fact]
    public void StaticLambda_WithoutCapture_Runs()
    {
        Assert.Equal(42, Call("staticLambdaWithoutCapture"));
    }

    // A block body has no expression to infer a delegate type from, so it needs a target type.
    [Fact]
    public void BlockLambda_WithoutTargetType_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "lambda-no-target.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("A lambda needs a delegate type to bind to", ex.Message, StringComparison.Ordinal);
    }

    // Each iteration's lambda keeps that iteration's value, so the three calls return 0, 1 and 2.
    [Fact]
    public void ForLoop_LambdasKeepTheirOwnIteration()
    {
        Assert.Equal(3, Call("loopLambdasKeepTheirIteration"));
    }

    // A let inside a lambda body that a nested lambda reads is shared with it, so the nested lambda sees the value.
    [Fact]
    public void NestedLambda_ReadsLetOfItsEnclosingLambda()
    {
        Assert.Equal(7, Call("nestedLambdaSharesItsOwnLet"));
    }

    // An expected Expression<TDelegate> receives a tree of the body, which is compiled and run like any delegate.
    [Fact]
    public void ExpressionTree_BuildsAndRunsItsBody()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-tree.scs")],
            "--lang-version", "experimental", "--root-namespace", "ExpressionTreeTestOut"));

        Assert.Equal(7, CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("addsLiteral", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
    }

    // A comparison and a negation are tree nodes too, so the compiled tree yields the same values as the operators.
    [Fact]
    public void ExpressionTree_ComparisonAndNegation_YieldTheOperatorValues()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-tree.scs")],
            "--lang-version", "experimental", "--root-namespace", "ExpressionTreeOperatorsOut"));
        var globals = CompilerRunner.ProgramGlobals(assembly);

        Assert.Equal(true, globals.GetMethod("greaterThanTwo", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
        Assert.Equal(-5, globals.GetMethod("negatesValue", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
    }

    // The tree reads the captured variable through its box, so it sees the value the variable has when the tree runs.
    [Fact]
    public void ExpressionTree_CapturedVariable_SeesItsCurrentValue()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-tree.scs")],
            "--lang-version", "experimental", "--root-namespace", "ExpressionTreeCaptureOut"));

        Assert.Equal(25, CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("readsCapturedAfterChange", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
    }

    [Fact]
    public void ExpressionTree_BlockBody_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "expression-tree-block.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([fixture], "--lang-version", "experimental"));

        Assert.Contains("cannot be used in an expression tree", ex.Message, StringComparison.Ordinal);
    }

    // An await inside an expression tree has no tree form yet, so it is reported at the await.
    [Fact]
    public void ExpressionTree_Await_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "expression-tree-await.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([fixture], "--lang-version", "experimental"));

        Assert.Contains("cannot be used in an expression tree", ex.Message, StringComparison.Ordinal);
    }

    // The short form Expression<T> holds the tree of a parameterless lambda whose body is the expression.
    [Fact]
    public void ExpressionTree_ShortForm_BuildsTheExpressionAsItsBody()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-tree.scs")],
            "--lang-version", "experimental", "--root-namespace", "ExpressionTreeShortOut"));

        Assert.Equal(5, CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("shortFormSum", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null));
    }

    // A call inside an expression tree is not supported yet, so it is reported at the call instead of failing the IR.
    [Fact]
    public void ExpressionTree_Call_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-call.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([fixture], "--lang-version", "experimental"));

        Assert.Contains("A call cannot be used in an expression tree yet", ex.Message, StringComparison.Ordinal);
    }

    // Expression trees are experimental, so the default language version reports them.
    [Fact]
    public void ExpressionTree_InLatestVersion_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-tree.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("expression trees is experimental", ex.Message, StringComparison.Ordinal);
    }

    // A lambda parameter without a type takes the type of the delegate it is bound to.
    [Fact]
    public void UntypedParameter_TakesTheTypeOfTheTarget()
    {
        Assert.Equal(5, Call("untypedParameterFromTarget"));
    }

    // Without a target type there is no type for the parameter, so it is reported.
    [Fact]
    public void UntypedParameter_WithoutTargetType_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "lambda-untyped-no-target.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("A lambda needs a delegate type to bind to", ex.Message, StringComparison.Ordinal);
    }
}