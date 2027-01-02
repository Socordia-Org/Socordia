using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `&&` and `||` combine conditions, bind tighter than a comparison of whole numbers, and evaluate their right side
// only when the left side does not already decide the result.
public class BooleanOperatorTests
{
    [Fact]
    public void CustomAndAndOr_CanBeOverloaded()
    {
        var source = Path.Combine(Path.GetTempPath(), $"boolean_overload_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            public class Condition
            {
                let value: bool;

                public constructor(value: bool)
                {
                    self.value = value;
                }

                operator func bitwise_and(lhs: Condition, rhs: Condition) -> bool
                {
                    return lhs.value && rhs.value;
                }

                operator func bitwise_or(lhs: Condition, rhs: Condition) -> bool
                {
                    return lhs.value || rhs.value;
                }
            }

            func callAnd() -> bool
            {
                return Condition::new(true) && Condition::new(false);
            }

            func callOr() -> bool
            {
                return Condition::new(false) || Condition::new(true);
            }

            func main() { }
            """);

        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([source]));
        var globals = CompilerRunner.ProgramGlobals(assembly);

        Assert.Equal(false, globals.GetMethod("callAnd", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null));
        Assert.Equal(true, globals.GetMethod("callOr", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null));
    }

    private static Type Globals()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "boolean-operators.scs"));

        return CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));
    }

    private static int Call(Type globals, string name, params object[] arguments) =>
        (int)globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, arguments)!;

    [Theory]
    [InlineData(true, true, 1)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    [InlineData(false, false, 0)]
    public void And_HoldsWhenBothSidesHold(bool left, bool right, int expected)
    {
        Assert.Equal(expected, Call(Globals(), "andBoth", left, right));
        Assert.Equal(expected, Call(Globals(), "andWord", left, right));
    }

    [Theory]
    [InlineData(true, true, 1)]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 1)]
    [InlineData(false, false, 0)]
    public void Or_HoldsWhenEitherSideHolds(bool left, bool right, int expected)
    {
        Assert.Equal(expected, Call(Globals(), "orEither", left, right));
        Assert.Equal(expected, Call(Globals(), "orWord", left, right));
    }

    // The divisor that the left side rejects is never divided by, so the call returns instead of throwing.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 1)]
    [InlineData(10, 0)]
    [InlineData(20, 0)]
    public void And_SkipsTheRightSideWhenTheLeftSideFails(int value, int expected)
    {
        Assert.Equal(expected, Call(Globals(), "safeDivide", value));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 1)]
    [InlineData(10, 0)]
    [InlineData(20, 0)]
    public void Or_SkipsTheRightSideWhenTheLeftSideHolds(int value, int expected)
    {
        Assert.Equal(expected, Call(Globals(), "guardedDivide", value));
    }

    [Fact]
    public void Addition_BindsTighterThanAComparison()
    {
        var globals = Globals();

        Assert.Equal(1, Call(globals, "sumEquals", 3, 1, 2));
        Assert.Equal(0, Call(globals, "sumEquals", 3, 2, 2));
    }

    [Fact]
    public void And_BindsTighterThanOr()
    {
        var globals = Globals();

        Assert.Equal(0, Call(globals, "andBeforeOr", false, false, false));
        Assert.Equal(1, Call(globals, "andBeforeOr", false, true, true));
        Assert.Equal(0, Call(globals, "andBeforeOr", false, true, false));
        Assert.Equal(1, Call(globals, "andBeforeOr", true, false, false));
    }

    [Fact]
    public void Comparison_BindsTighterThanAnd()
    {
        var globals = Globals();

        Assert.Equal(1, Call(globals, "comparisonAfterAnd", 1, 3, 1, 3));
        Assert.Equal(0, Call(globals, "comparisonAfterAnd", 1, 3, 3, 1));
        Assert.Equal(0, Call(globals, "comparisonAfterAnd", 3, 1, 1, 3));
    }
}
