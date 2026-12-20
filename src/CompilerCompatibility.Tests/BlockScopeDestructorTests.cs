using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Every block opens a scope and calls the destructors of the variables declared in it when the block ends.
public class BlockScopeDestructorTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "block-scope-destructor.scs"))));

    private static Type Globals => CompilerRunner.ProgramGlobals(Compiled.Value);

    private static object? Call(string name) =>
        Globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

    // The inner block cleans its variables in reverse declaration order when it ends, and the outer variable is
    // cleaned only when the function body ends, after the returned value has been computed.
    [Fact]
    public void NestedBlock_CleansInnerVariablesInReverseOrder() => Assert.Equal(329, Call("nestedBlock"));

    // The variables of the function body live in a block scope as well, so they are destroyed when the body ends.
    [Fact]
    public void FunctionBody_CleansItsVariables() => Assert.Equal(4, Call("bodyScopeCleaned"));

    // A return leaves the block scopes on the way, so their variables are destroyed before the caller continues.
    [Fact]
    public void Return_CleansNestedScopes() => Assert.Equal(657, Call("earlyReturnResult"));

    // Breaking out of a loop cleans the variables declared in the block left behind.
    [Fact]
    public void Break_CleansTheLoopBodyScope() => Assert.Equal(12, Call("breaks"));

    // Continuing cleans the loop body scope before the next iteration begins.
    [Fact]
    public void Continue_CleansTheLoopBodyScope() => Assert.Equal(123, Call("continues"));

    // A throw cleans the scopes inside the catch clause that handles it, and the handler still runs.
    [Fact]
    public void Throw_CleansScopesBeforeTheCatchRuns() => Assert.Equal(548, Call("throwCaught"));

    // An uncaught throw leaves every block scope of the function.
    [Fact]
    public void UncaughtThrow_CleansAllScopes()
    {
        Assert.Throws<TargetInvocationException>(() => Call("throwsUncaught"));
        Assert.Equal(1, Call("traceAfterUncaught"));
    }

    // A return from a try with a finally destroys the try block's variables, then the finally block runs, then the
    // return value is handed back.
    [Fact]
    public void ReturnInTryFinally_CleansBeforeFinally() => Assert.Equal(172, Call("returnInTryFinallyResult"));
}
