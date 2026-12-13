using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A number widens implicitly wherever a wider type is expected, and a value type reaches `obj` through a box. A
// narrowing number stays an error, because it would lose information.
public class ImplicitConversionTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "conversions.scs"))));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    // The declared type decides the type of the local, so the value is stored as an `i64`.
    [Fact]
    public void Declaration_WidensTheValue() => Assert.Equal(3L, Call("widenInDeclaration"));

    [Fact]
    public void Assignment_WidensTheValue() => Assert.Equal(7L, Call("widenInAssignment"));

    // `3` is an `i32`, so the argument is widened to the `i64` parameter.
    [Fact]
    public void Argument_WidensTheValue() => Assert.Equal(6L, Call("widenInArgument"));

    [Fact]
    public void ReturnValue_WidensToTheReturnType() => Assert.Equal(3L, Call("widenInReturn"));

    [Fact]
    public void FieldStore_WidensTheValue() => Assert.Equal(5L, Call("widenInField"));

    [Fact]
    public void ConstructorArgument_WidensTheValue() => Assert.Equal(2L, Call("widenInConstructor"));

    [Fact]
    public void ArrayElementStore_WidensTheValue() => Assert.Equal(9L, Call("widenInArrayElement"));

    // An `i64` and an `i32` are added as two `i64`, so the sum keeps the wider type.
    [Fact]
    public void MixedArithmetic_PromotesToTheWiderType() => Assert.Equal(11L, Call("mixedArithmetic"));

    // A comparison takes the same promotion, so an `i64` is compared with a widened `i32`.
    [Fact]
    public void MixedComparison_PromotesToTheWiderType() => Assert.Equal(true, Call("mixedComparison"));

    [Fact]
    public void Declaration_WidensAnIntegerToAFloat() => Assert.Equal(3.0, Call("widenToFloat"));

    // The boxed value answers with its own text, so the call through `obj` reaches the override of the runtime type.
    [Fact]
    public void Boxing_KeepsTheRuntimeType() => Assert.Equal("42", Call("boxIntoObject"));

    [Fact]
    public void Boxing_WorksForAnArgument() => Assert.Equal("42", Call("boxIntoParameter"));

    // A narrowing number loses information, so it is reported where it is written instead of reaching the IR.
    [Fact]
    public void Narrowing_IsReportedAsAMismatch()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "narrowing-mismatch.scs");

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("Type mismatch", ex.Message);
        Assert.DoesNotContain("IR verification", ex.Message);
    }

    // An unsigned number reaches no wider integer yet, so the pair is reported instead of crashing while emitting.
    [Fact]
    public void UnsignedPromotion_ReportsThatTheTypesHaveNoCommonType()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "unsigned-promotion.scs");

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("no common type", ex.Message);
        Assert.DoesNotContain("Operation is not valid", ex.Message);
    }

    [Fact]
    public void UnsignedWidening_IsReportedAsAMismatch()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "unsigned-widening.scs");

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("Type mismatch", ex.Message);
        Assert.DoesNotContain("Operation is not valid", ex.Message);
    }
}
