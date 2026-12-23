using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `decimal` is the exact decimal type of the runtime: a literal is written with the suffix `m`, and the value is built
// from its digits, so it does not depend on the culture of the machine that compiles or runs the program.
public class DecimalTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "decimal.scs"))));

    private static object? Call(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    private static object? Call(string name, params object[] arguments) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, arguments);

    // `1.5m` keeps the digits that were written, including the scale.
    [Fact]
    public void DecimalLiteral_KeepsTheWrittenDigits()
    {
        Assert.Equal(1.5m, Call("exact"));
    }

    [Fact]
    public void DecimalLiteral_WithoutAFraction() => Assert.Equal(42m, Call("whole"));

    // Arithmetic runs over the operators of `System.Decimal`, so it stays exact.
    [Fact]
    public void Decimal_AddsExactly() => Assert.Equal(3.75m, Call("sum"));

    // `decimal` is a primitive name, so it also stands as a parameter type, and its members are reachable.
    [Fact]
    public void Decimal_IsAPrimitiveType()
    {
        Assert.Equal(2m, Call("withParameter", 1.5m));
        Assert.Equal(2.5m.ToString(), Call("asText"));
    }

    // A suffix names the type of the number and is checked against its range.
    [Fact]
    public void SuffixedLiterals_HaveTheirNamedType()
    {
        Assert.Equal((ushort)1024, Call("small"));
        Assert.Equal(1024L, Call("wide"));
        Assert.Equal(1.5f, Call("single"));
    }

    // A lambda without a target type takes its result type from its body, so the type of a `decimal` literal is
    // needed without emitting a value.
    [Fact]
    public void DecimalLiteral_InALambdaWithoutTargetType() => Assert.Equal(1.5m, Call("inferred"));

    // A global or static field initializer of a `decimal` literal is built in the type's static constructor, since the
    // runtime has no constant form for it.
    [Fact]
    public void DecimalLiteral_InAGlobalAndAStaticField()
    {
        var assembly = Compiled.Value;
        var global = CompilerRunner.ProgramGlobals(assembly)
            .GetField("globalLiteral", BindingFlags.Public | BindingFlags.Static)!
            .GetValue(null);
        var staticField = assembly.GetTypes().Single(type => type.Name == "DecimalHolder")
            .GetField("Value", BindingFlags.Public | BindingFlags.Static)!
            .GetValue(null);

        Assert.Equal(1.5m, global);
        Assert.Equal(2.25m, staticField);
    }

    // A number that its suffix cannot hold is reported instead of wrapping around.
    [Fact]
    public void SuffixedLiteral_OutOfRange_IsReported()
    {
        var source = Path.Combine(Path.GetTempPath(), $"decimal_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, "func main() { let small = 300ub; }");

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("does not fit 'Byte'", ex.Message, StringComparison.Ordinal);
    }
}
