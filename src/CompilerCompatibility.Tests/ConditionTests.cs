using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// The branch of an if runs when its condition holds. Regression: the condition used to be negated before the branch,
// so an if ran its body for a condition that was false, and the null check of a `!` parameter threw for every
// argument but none.
public class ConditionTests
{
    private static (Type Globals, Type Box) Compile()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "conditions.scs"));
        var assembly = Assembly.LoadFrom(dll);

        return (CompilerRunner.ProgramGlobals(assembly),
            assembly.GetTypes().Single(type => type.Name == "Box"));
    }

    private static int Call(Type globals, string name, params object[] arguments) =>
        (int)globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, arguments)!;

    // A comparison written directly in the condition takes the branch when it holds.
    [Fact]
    public void Comparison_InAnIf_TakesTheBranchWhenItHolds()
    {
        var (globals, _) = Compile();

        Assert.Equal(1, Call(globals, "ifLess", 1, 3));
        Assert.Equal(0, Call(globals, "ifLess", 3, 1));
        Assert.Equal(0, Call(globals, "ifLess", 2, 2));

        Assert.Equal(1, Call(globals, "ifEqual", 2, 2));
        Assert.Equal(0, Call(globals, "ifEqual", 1, 3));
    }

    // The else block is the branch of the false condition, so the two are not swapped.
    [Fact]
    public void Else_RunsWhenTheConditionDoesNotHold()
    {
        var (globals, _) = Compile();

        Assert.Equal(1, Call(globals, "ifElse", 1, 3));
        Assert.Equal(-1, Call(globals, "ifElse", 3, 1));
    }

    // A condition that is a call is an instruction of its own, so it is attached before the branch that tests it.
    [Fact]
    public void Call_InAnIf_IsEmittedBeforeTheBranch()
    {
        var (globals, _) = Compile();

        Assert.Equal(1, Call(globals, "ifCall", 1, 3));
        Assert.Equal(0, Call(globals, "ifCall", 3, 1));
    }

    // The body repeats while the condition holds, and a do-while runs it once before the first test.
    [Fact]
    public void Call_InALoopCondition_RepeatsTheBody()
    {
        var (globals, _) = Compile();

        Assert.Equal(6, Call(globals, "whileSum", 4));
        Assert.Equal(0, Call(globals, "whileSum", 0));

        Assert.Equal(1, Call(globals, "doWhileCount", 0));
        Assert.Equal(3, Call(globals, "doWhileCount", 3));
    }

    [Fact]
    public void Negation_OfABool_IsABool()
    {
        var (globals, _) = Compile();
        var negated = globals.GetMethod("negated", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal(0, negated.Invoke(null, [true]));
        Assert.Equal(1, negated.Invoke(null, [false]));
    }

    // `a != b` on strings compared by content and negated with a bitwise not, which produced an int. A condition
    // rejected it, so the negated comparison is a bool now.
    [Fact]
    public void Strings_CompareByContent()
    {
        var (globals, _) = Compile();
        var same = globals.GetMethod("sameText", BindingFlags.Public | BindingFlags.Static)!;
        var other = globals.GetMethod("otherText", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal(1, same.Invoke(null, ["a", "a"]));
        Assert.Equal(0, same.Invoke(null, ["a", "b"]));

        Assert.Equal(0, other.Invoke(null, ["a", "a"]));
        Assert.Equal(1, other.Invoke(null, ["a", "b"]));
    }

    // A condition that is already known keeps the branch that runs, and the return behind it does not reach the block
    // that the terminator already closed.
    [Fact]
    public void ConstantCondition_KeepsTheBranchThatRuns()
    {
        var (globals, _) = Compile();

        Assert.Equal(1, Call(globals, "constCondReturn"));
    }

    // The else body belongs to the false path, so the then branch never runs it.
    [Fact]
    public void Else_RunsOnTheFalsePathOnly()
    {
        var (globals, _) = Compile();

        Assert.Equal(1, Call(globals, "branchPicked", true));
        Assert.Equal(2, Call(globals, "branchPicked", false));
    }

    // A returning else ends the block after the if, and a default return keeps it valid without making it reachable.
    [Fact]
    public void BothBranchesReturn_LeaveTheCodeAfterTheIfUnreachable()
    {
        var (globals, _) = Compile();

        Assert.Equal(1, Call(globals, "bothBranchesReturn", 5));
        Assert.Equal(-1, Call(globals, "bothBranchesReturn", -5));
        Assert.Equal(-1, Call(globals, "bothBranchesReturn", 0));
    }

    // The branch that does not end still reaches the code after the if, whichever side it is.
    [Fact]
    public void BranchThatFallsThrough_ReachesTheCodeAfterTheIf()
    {
        var (globals, _) = Compile();

        Assert.Equal(7, Call(globals, "onlyElseReturns", true));
        Assert.Equal(-1, Call(globals, "onlyElseReturns", false));

        Assert.Equal(1, Call(globals, "onlyThenReturns", true));
        Assert.Equal(7, Call(globals, "onlyThenReturns", false));
    }

    // A statement behind a return inside a block is unreachable and is not emitted behind the terminator.
    [Fact]
    public void StatementBehindAReturn_InABlock_IsDropped()
    {
        var (globals, _) = Compile();

        Assert.Equal(1, Call(globals, "deadInsideBlock", true));
        Assert.Equal(0, Call(globals, "deadInsideBlock", false));
    }

    // A `!` parameter is checked against none, so the call throws for none and passes every instance.
    [Fact]
    public void NotNullParameter_ThrowsForNoneOnly()
    {
        var (globals, box) = Compile();
        var unbox = globals.GetMethod("unbox", BindingFlags.Public | BindingFlags.Static)!;

        var instance = box.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == 1)
            .Invoke([5]);

        Assert.Equal(5, unbox.Invoke(null, [instance]));

        var thrown = Assert.Throws<TargetInvocationException>(() => unbox.Invoke(null, [null]));
        Assert.IsType<ArgumentNullException>(thrown.InnerException);
    }
}
