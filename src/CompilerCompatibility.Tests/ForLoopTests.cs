using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `for x in a..b` walks a range. Both bounds are included, the direction follows their order, and the bound is
// evaluated once.
public class ForLoopTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "for.scs"))));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    // 1 + 2 + 3 + 4: the upper bound belongs to the range.
    [Fact]
    public void UpperBound_IsIncluded() => Assert.Equal(10, Call("sumUp"));

    // `4..1` counts down, so the same values are added in the other order.
    [Fact]
    public void Range_CountsDownWhenTheFirstBoundIsLarger() => Assert.Equal(10, Call("sumDown"));

    // Both bounds equal means one iteration, not none.
    [Fact]
    public void EqualBounds_RunOnce() => Assert.Equal(1, Call("singleStep"));

    [Fact]
    public void Break_LeavesTheLoop() => Assert.Equal(6, Call("stoppedEarly"));

    // `continue` still advances the loop variable, otherwise the loop would never end.
    [Fact]
    public void Continue_AdvancesTheLoopVariable() => Assert.Equal(3, Call("skipped"));

    // The bounds are evaluated once, so a call in a bound runs a single time.
    [Fact]
    public void Bound_IsEvaluatedOnce() => Assert.Equal(31, Call("counted"));

    [Fact]
    public void NestedLoops_RunTheInnerOnePerOuterStep() => Assert.Equal(6, Call("nested"));
    // A label on the outer loop lets the inner one break out of both.
    [Fact]
    public void Label_LeavesTheOuterLoop() => Assert.Equal(1, Call("labeled"));

    // The loop variable may name its type; the bounds give it either way.
    [Fact]
    public void LoopVariable_MayDeclareItsType() => Assert.Equal(6, Call("typed"));

    // A name that is already taken is reported instead of silently sharing the outer variable.
    [Fact]
    public void NameAlreadyTaken_IsReported()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "for-name-taken.scs")));

        Assert.Contains("'x' is already declared", ex.Message);
    }

    // Bounds that are not integers are reported before a loop is built.
    [Fact]
    public void UnitBounds_AreReported()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "for-unit-bounds.scs")));

        Assert.Contains("needs integer bounds", ex.Message);
    }

    // A descending range also reaches a zero bound: 3, 2, 1, 0 with `+1` written per step.
    [Fact]
    public void DescendingRange_ReachesZero() => Assert.Equal(4321, Call("downToZero"));

    // The body does not need braces; the bound ends before the first name of the statement.
    [Fact]
    public void Body_WithoutBraces_Works() => Assert.Equal(6, Call("bracelessBody"));

    // A name after the bound is a separate token, not a literal suffix like `1024us`.
    [Fact]
    public void NameAfterBound_IsNotASuffix() => Assert.Equal(21, Call("suffixAndName"));
}
