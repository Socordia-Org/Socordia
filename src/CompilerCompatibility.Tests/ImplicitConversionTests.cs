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
        CompilerRunner.ProgramGlobals(Compiled.Value)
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

    // Unsigned integers zero-extend into wider integers, decimals and floats.
    [Fact]
    public void UnsignedWidening_ZeroExtendsIntoWiderTypes()
    {
        var source = Path.Combine(Path.GetTempPath(), $"unsigned_widening_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            func u8ToI64(value: u8) -> i64 { return value; }
            func u16ToI64(value: u16) -> i64 { return value; }
            func u32ToI64(value: u32) -> i64 { return value; }
            func u8ToU64(value: u8) -> u64 { return value; }
            func u16ToU64(value: u16) -> u64 { return value; }
            func u32ToU64(value: u32) -> u64 { return value; }
            func u32ToI64Local(value: u32) -> i64 { let wide: i64 = value; return wide; }
            func addU8I16(a: u8, b: i16) -> i16 { return a + b; }
            func u8ToDecimal(value: u8) -> decimal { return value; }
            func u32ToDecimal(value: u32) -> decimal { return value; }
            func u32ToDouble(value: u32) -> f64 { return value; }
            func main() { }
            """);

        try
        {
            var globals = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(CompilerRunner.Compile(source)));

            Assert.Equal(255L, globals.GetMethod("u8ToI64")!.Invoke(null, [(byte)255]));
            Assert.Equal(65535L, globals.GetMethod("u16ToI64")!.Invoke(null, [(ushort)65535]));
            Assert.Equal(4294967295L, globals.GetMethod("u32ToI64")!.Invoke(null, [uint.MaxValue]));
            Assert.Equal(255UL, globals.GetMethod("u8ToU64")!.Invoke(null, [(byte)255]));
            Assert.Equal(65535UL, globals.GetMethod("u16ToU64")!.Invoke(null, [(ushort)65535]));
            Assert.Equal(4294967295UL, globals.GetMethod("u32ToU64")!.Invoke(null, [uint.MaxValue]));
            Assert.Equal(4294967295L, globals.GetMethod("u32ToI64Local")!.Invoke(null, [uint.MaxValue]));
            Assert.Equal((short)300, globals.GetMethod("addU8I16")!.Invoke(null, [(byte)200, (short)100]));
            Assert.Equal(255m, globals.GetMethod("u8ToDecimal")!.Invoke(null, [(byte)255]));
            Assert.Equal(4294967295m, globals.GetMethod("u32ToDecimal")!.Invoke(null, [uint.MaxValue]));
            Assert.Equal((double)uint.MaxValue, globals.GetMethod("u32ToDouble")!.Invoke(null, [uint.MaxValue]));
        }
        finally
        {
            File.Delete(source);
        }
    }
}
