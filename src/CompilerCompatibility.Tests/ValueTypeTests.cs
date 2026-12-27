using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// The value types of Socordia.Base: `Trimmed` trims a string, `Bounded` rejects a value outside its range and `Clamped`
// moves it into the range.
public class ValueTypeTests
{
    private const string Definitions = """
        module App;

        func trimmedAsString(s: string) -> string { let t: Socordia.Base.Values.Trimmed = s; return t as string; }

        func clampedPercent(v: i32) -> i32 { let c = Socordia.Base.Values.Clamped<i32>::new(v, 0, 100); return c.Value; }

        func boundedPercent(v: i32) -> i32 { let b = Socordia.Base.Values.Bounded<i32>::new(v, 0, 100); return b.Value; }

        func withinRange(v: i32) -> bool { return Socordia.Base.Values.Bounded<i32>::IsWithin(v, 0, 100); }

        func normalizedAsString(s: string) -> string { let n: Socordia.Base.Values.Normalized = s; return n as string; }

        func normalizedEqual(a: string, b: string) -> bool
        {
            let x: Socordia.Base.Values.Normalized = a;
            let y: Socordia.Base.Values.Normalized = b;
            return x == y;
        }

        func redactedMask(s: string, visible: i32) -> string
        {
            let r = Socordia.Base.Values.Redacted::new(s, visible);
            return r.Masked();
        }

        func main() { }
        """;

    private static readonly Lazy<Type> Globals = new(() =>
    {
        var source = Path.Combine(Path.GetTempPath(), $"values_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, Definitions);

        var dll = CompilerRunner.CompileWith([source, .. CompilerRunner.BaseLibrarySources]);
        return CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));
    });

    private static object? Call(string name, params object[] arguments) =>
        Globals.Value.GetMethod(name)!.Invoke(null, arguments);

    // Surrounding whitespace is removed, and whitespace alone becomes the empty string.
    [Fact]
    public void Trimmed_RemovesTheWhitespaceAtBothEnds()
    {
        Assert.Equal("Anna", Call("trimmedAsString", "  Anna  "));
        Assert.Equal("", Call("trimmedAsString", "   "));
    }

    // A value inside the range is kept, and a value above or below it is moved to the nearest bound.
    [Fact]
    public void Clamped_MovesAnOutOfRangeValueToTheBound()
    {
        Assert.Equal(42, Call("clampedPercent", 42));
        Assert.Equal(100, Call("clampedPercent", 120));
        Assert.Equal(0, Call("clampedPercent", -5));
    }

    // A value outside the range is an error, not a silent change.
    [Fact]
    public void Bounded_RejectsAValueOutsideTheRange()
    {
        Assert.Equal(42, Call("boundedPercent", 42));

        var thrown = Assert.Throws<TargetInvocationException>(() => Call("boundedPercent", 105));
        Assert.IsType<ArgumentOutOfRangeException>(thrown.InnerException);
    }

    [Fact]
    public void Bounded_IsWithinReportsBothSides()
    {
        Assert.True((bool)Call("withinRange", 42)!);
        Assert.False((bool)Call("withinRange", 105)!);
    }

    // Trimming, lowercasing and Unicode normalization give one canonical text.
    [Fact]
    public void Normalized_CanonicalizesTheText()
    {
        Assert.Equal("max@example.com", Call("normalizedAsString", "  Max@Example.com "));
    }

    // Two texts that differ only in case or whitespace are the same value.
    [Fact]
    public void Normalized_EqualTextsAreEqual()
    {
        Assert.True((bool)Call("normalizedEqual", "Max@Example.com", "max@example.com ")!);
        Assert.False((bool)Call("normalizedEqual", "max@example.com", "anna@example.com")!);
    }

    // Masking keeps only the last characters, and a text shorter than that is hidden completely.
    [Fact]
    public void Redacted_MasksAllButTheLastCharacters()
    {
        Assert.Equal("************4242", Call("redactedMask", "4111111111114242", 4));
        Assert.Equal("***", Call("redactedMask", "abc", 4));
    }
}
