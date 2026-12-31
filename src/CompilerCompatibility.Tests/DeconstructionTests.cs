using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `let (x, y) = p;` declares one name per field value the Deconstruct mixin hands out, in declaration order - the
// counterpart of C#'s `var (x, y) = p;`.
public class DeconstructionTests
{
    private static readonly string Mixin =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "Deconstruct.scs");

    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "deconstruction.scs"),
            Mixin
        ], "--root-namespace", "DeconstructionTestOut")));

    private static object? Call(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void Deconstruction_HandsOutTheFieldValues()
    {
        Assert.Equal(34, Call("destructPoint"));
        Assert.Equal(56, Call("destructOther"));
    }

    // A scalar is copied into every name, so both names hold the value: 21 + 21.
    [Fact]
    public void Deconstruction_OfAScalar_CopiesTheValueToEachName()
    {
        Assert.Equal(42, Call("destructScalar"));
    }

    // A tuple literal gives each name the element at its position: 3 * 10 + 4.
    [Fact]
    public void Deconstruction_OfATupleLiteral_GivesEachNameItsElement()
    {
        Assert.Equal(34, Call("destructTuple"));
    }

    // The instance is a temporary, so it has to be kept alive for the call that reads its fields.
    [Fact]
    public void Deconstruction_TakesTheValueOfATemporary()
    {
        Assert.Equal(78, Call("destructTemporary"));
    }

    // Every field keeps its type: a string stays a string and an i32 stays an i32.
    [Fact]
    public void Deconstruction_HandsOutFieldsOfEveryType()
    {
        Assert.Equal("Ada", Call("destructPerson"));
        Assert.Equal(36, Call("destructAge"));
    }

    [Fact]
    public void Deconstruction_MutableNamesAreAssignable()
    {
        Assert.Equal(112, Call("destructMutable"));
    }

    // Without the mixin there is no method to call, so the declaration is reported instead of reading a default value.
    [Fact]
    public void Deconstruction_OfATypeWithoutTheMixin_IsReported()
    {
        var program = Source("""
            public struct P includes Constructor { let X: i32; let Y: i32; }
            func main() { let p = P::new(1, 2); let (x, y) = p; }
            """);

        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([program]));

        Assert.Contains("has no Deconstruct with 2 out parameters", error.Message);
    }

    [Fact]
    public void Deconstruction_TupleWithAnotherCount_IsReported()
    {
        var program = Source("""
            func main() { let (x, y) = (1, 2, 3); }
            """);

        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([program]));

        Assert.Contains("cannot fill 2 names", error.Message);
    }

    [Fact]
    public void Deconstruction_WithMoreNamesThanFields_IsReported()
    {
        var program = Source("""
            public struct P includes Constructor, Deconstruct { let X: i32; let Y: i32; }
            func main() { let p = P::new(1, 2); let (x, y, z) = p; }
            """);

        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([program, Mixin]));

        Assert.Contains("has no Deconstruct with 3 out parameters", error.Message);
    }

    // The names are declared like plain `let` ones, so assigning to them is what an immutable variable always reports.
    [Fact]
    public void Deconstruction_NamesAreImmutableByDefault()
    {
        var program = Source("""
            public struct P includes Deconstruct { prop X: i32 { get; set; } prop Y: i32 { get; set; } constructor(x: i32, y: i32) { X = x; Y = y; } }
            func main() { let p = P::new(1, 2); let (x, y) = p; x = 5; }
            """);

        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([program, Mixin]));

        Assert.Contains("Variable 'x' is not mutable", error.Message);
    }

    // A name from a deconstruction that a lambda reads is shared with it, so the lambda sees the value the name holds.
    [Fact]
    public void Deconstruction_NameReadByALambda_IsSharedWithIt()
    {
        var source = Source(
            "import System;\n" +
            "public mut struct Pair includes Deconstruct {\n    prop X: i32 { get; set; }\n    prop Y: i32 { get; set; }\n    constructor(x: i32, y: i32) { X = x; Y = y; }\n}\n" +
            "func main() { }\n" +
            "public func capture() -> i32 {\n" +
            "    let pair = Pair::new(3, 4);\n" +
            "    let (a, b) = pair;\n" +
            "    let read: Func<i32> = () => a;\n" +
            "    return read() + b;\n" +
            "}\n");

        var compiled = Assembly.LoadFrom(CompilerRunner.CompileWith([source, Mixin], "--root-namespace", "DeconstructionCaptureOut"));
        var result = CompilerRunner.ProgramGlobals(compiled)
            .GetMethod("capture", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(7, result);
    }
}