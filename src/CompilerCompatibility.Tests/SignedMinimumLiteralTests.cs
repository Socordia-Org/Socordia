using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// The smallest value of a signed type has digits that only fit the type together with the `-`.
public class SignedMinimumLiteralTests
{
    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"minimum_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void SignedMinimum_IsALiteralOfItsType()
    {
        const string source = """
            public func byteMin() -> i8 { return -128b; }
            public func shortMin() -> i16 { return -32_768s; }
            public func intMin() -> i32 { return -2147483648; }
            public func longMin() -> i64 { return -9223372036854775808l; }
            public func aboveMin() -> i32 { return -2147483648 + 1; }
            public func negatedTwice() -> i32 { return - -2147483648; }
            public func isMin(value: i32) -> bool {
                return match value {
                    -2147483648 => true,
                    _ => false,
                };
            }
            """;
        var globals = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(CompilerRunner.CompileLibrary(Source(source))));

        object? Call(string name, params object[] arguments) =>
            globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, arguments);

        Assert.Equal(sbyte.MinValue, Call("byteMin"));
        Assert.Equal(short.MinValue, Call("shortMin"));
        Assert.Equal(int.MinValue, Call("intMin"));
        Assert.Equal(long.MinValue, Call("longMin"));
        Assert.Equal(int.MinValue + 1, Call("aboveMin"));
        Assert.Equal(int.MinValue, Call("negatedTwice"));
        Assert.Equal(true, Call("isMin", int.MinValue));
    }

    [Theory]
    [InlineData("128b", "does not fit 'SByte'")]
    [InlineData("-129b", "does not fit 'SByte'")]
    [InlineData("0 - 128b", "does not fit 'SByte'")]
    [InlineData("-(128b)", "does not fit 'SByte'")]
    [InlineData("2147483648", "does not fit an i32")]
    [InlineData("-2147483649", "does not fit an i32")]
    public void MagnitudeWithoutItsSign_IsStillReported(string expression, string message)
    {
        var source = Source($"public func f() {{ let value = {expression}; }}");

        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileLibrary(source));

        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }
}
