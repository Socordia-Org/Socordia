using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `for x in a..b` walks a range with both bounds included, `for x in a..<b` stops before the upper one. The
// direction follows the order of the bounds, and the bound is evaluated once.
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

    // `1..<4` stops before the upper bound: 1 + 2 + 3.
    [Fact]
    public void UpperBound_IsExcluded() => Assert.Equal(6, Call("untilUp"));

    // The exclusive bound applies downwards as well: 3 + 2, and the loop stops before 1.
    [Fact]
    public void ExclusiveRange_CountsDownToTheBound() => Assert.Equal(5, Call("untilDown"));

    // Equal bounds are one step when the upper one is included, but none when it is excluded.
    [Fact]
    public void ExclusiveRange_WithEqualBounds_IsEmpty() => Assert.Equal(0, Call("untilEmpty"));

    // The exclusive bound is read like any other bound: once, before the loop.
    [Fact]
    public void ExclusiveBound_IsEvaluatedOnce() => Assert.Equal(6, Call("untilBound"));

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

    // A range is a value: an array with the values between the bounds.
    [Fact]
    public void Range_IsAnArrayOfTheValues()
    {
        Assert.Equal(4, Call("rangeLength"));
        Assert.Equal(3, Call("rangeLengthExclusive"));
        Assert.Equal(1, Call("rangeSingle"));
        Assert.Equal(0, Call("rangeEmpty"));
    }

    // The array follows the direction of the bounds, so `4..1` starts at 4 and ends at 1.
    [Fact]
    public void RangeValue_KeepsTheDirectionOfTheBounds()
    {
        Assert.Equal(3, Call("rangeElement"));
        Assert.Equal(41, Call("rangeDescending"));
    }

    // A range needs integer bounds wherever it stands, as a loop or as a value.
    [Fact]
    public void RangeWithNonIntegerBounds_IsReported()
    {
        var source = Path.Combine(Path.GetTempPath(), $"range_value_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, "func main() { let values = 1<cm>..3<cm>; }");

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("needs integer bounds", ex.Message, StringComparison.Ordinal);
    }
}
