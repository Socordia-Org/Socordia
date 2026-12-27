using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `Approx<T>` compares values with a tolerance through `~==`. A `~==` between two approximate values is a comparison of
// their tolerances: a value lies within the epsilon of the operand that carries it.
public class ApproxTests
{
    private const string Definitions = """
        module App;

        func near(a: f64, b: f64) -> bool
        {
            return Socordia.Base.Approx.Approx<f64>::Rel(a, 0.000001) ~== Socordia.Base.Approx.Approx<f64>::Rel(b, 0.000001);
        }

        func nearAbs(a: f64, b: f64, epsilon: f64) -> bool
        {
            return Socordia.Base.Approx.Approx<f64>::Abs(a, epsilon) ~== Socordia.Base.Approx.Approx<f64>::Abs(b, epsilon);
        }

        func nearDefault(a: f64, b: f64) -> bool
        {
            return Socordia.Base.Approx.Approx<f64>::Abs(a, 0.0) ~== Socordia.Base.Approx.Approx<f64>::Abs(b, 0.0);
        }

        func nearDecimal(a: decimal, b: decimal, epsilon: decimal) -> bool
        {
            return Socordia.Base.Approx.Approx<decimal>::Abs(a, epsilon) ~== Socordia.Base.Approx.Approx<decimal>::Abs(b, epsilon);
        }

        func direct(a: f64, b: f64) -> bool { return a ~== b; }

        func directSingle(a: f32, b: f32) -> bool { return a ~== b; }

        func directDecimal(a: decimal, b: decimal) -> bool { return a ~== b; }

        func main() { }
        """;

    private static readonly Lazy<Type> Globals = new(() =>
    {
        var source = Path.Combine(Path.GetTempPath(), $"approx_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, Definitions);

        var dll = CompilerRunner.CompileWith([source, .. CompilerRunner.BaseLibrarySources]);
        return CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));
    });

    private static bool Call(string name, params object[] arguments) =>
        (bool)Globals.Value.GetMethod(name)!.Invoke(null, arguments)!;

    // Values near zero: the absolute epsilon decides, a relative one would accept every pair of tiny values.
    [Fact]
    public void SmallValues_NearZero_AreComparedWithTheAbsoluteEpsilon()
    {
        Assert.True(Call("nearAbs", 0.0, 1e-12, 1e-9));
        Assert.False(Call("nearAbs", 0.0, 1e-6, 1e-9));
    }

    // Large values: `1e12 + 1.0` and `1e12` differ by 1, which an absolute epsilon of 1e-9 rejects, but a relative
    // epsilon of 1e-6 accepts, since 1 is far below 1e-6 of 1e12.
    [Fact]
    public void LargeValues_AreComparedRelativeToTheirMagnitude()
    {
        Assert.True(Call("near", 1e12 + 1.0, 1e12));
        Assert.False(Call("nearAbs", 1e12 + 1.0, 1e12, 1e-9));
    }

    [Fact]
    public void NaN_NeverEqualsAnything()
    {
        Assert.False(Call("nearDefault", double.NaN, double.NaN));
        Assert.False(Call("nearDefault", double.NaN, 0.0));
    }

    [Fact]
    public void Infinity_EqualsOnlyTheSameSign()
    {
        Assert.True(Call("nearDefault", double.PositiveInfinity, double.PositiveInfinity));
        Assert.False(Call("nearDefault", double.PositiveInfinity, double.NegativeInfinity));
        Assert.False(Call("nearDefault", double.PositiveInfinity, 1e308));
    }

    [Fact]
    public void NegativeZero_EqualsPositiveZero()
    {
        Assert.True(Call("nearDefault", -0.0, 0.0));
    }

    // `~==` works on the primitive floating-point types and decimal without an `Approx` wrapper, with a default tolerance.
    [Fact]
    public void PrimitiveFloat_EqualityWithinTheDefaultTolerance()
    {
        Assert.True(Call("direct", 0.1 + 0.2, 0.3));
        Assert.True(Call("direct", 1e12 + 1.0, 1e12));
        Assert.False(Call("direct", 1.0, 2.0));
    }

    [Fact]
    public void PrimitiveFloat_NaN_IsNeverEqual()
    {
        Assert.False(Call("direct", double.NaN, double.NaN));
    }

    [Fact]
    public void PrimitiveSingle_EqualityWithinTheDefaultTolerance()
    {
        Assert.True(Call("directSingle", 0.1f + 0.2f, 0.3f));
        Assert.False(Call("directSingle", 1.0f, 2.0f));
    }

    // Money: a rounding difference of 0.01 is more than the default decimal epsilon, so it does not count as equal.
    [Fact]
    public void Decimal_RoundingDifferenceOfACent_IsOutsideTheEpsilon()
    {
        Assert.False(Call("nearDecimal", 10.00m, 10.01m, 0.0000001m));
        Assert.True(Call("nearDecimal", 10.00m, 10.00000001m, 0.0000001m));
    }
}
