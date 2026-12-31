using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `il { ... }` emits raw CIL instructions into the compiled method.
public class InlineIlTests
{
    private static readonly Lazy<Assembly> Fixture = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "inline-il.scs"))));

    private static object? Call(string name, params object[] args)
    {
        var method = CompilerRunner.ProgramGlobals(Fixture.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        return method.Invoke(null, args.Length == 0 ? null : args);
    }

    [Fact]
    public void Add_LoadsParametersAndReturns()
    {
        Assert.Equal(42, Call("add", 20, 22));
    }

    [Fact]
    public void Loopy_LocalsAndBranchWork()
    {
        Assert.Equal(10, Call("loopy", 1));
        Assert.Equal(12, Call("loopy", 3));
    }

    [Fact]
    public void TypedExpression_LeavesOneValue()
    {
        Assert.Equal(3, Call("make"));
    }

    [Fact]
    public void Call_ResolvesMemberWithExplicitSignature()
    {
        Assert.Equal(42, Call("absValue", -42));
    }

    [Fact]
    public void Call_SelectsAnOverloadFromTheStack()
    {
        Assert.Equal(42, Call("absFromStack", -42));
    }

    [Fact]
    public void Newobj_ResolvesConstructor()
    {
        Assert.Equal("42", Call("bigFromInt", 42)!.ToString());
    }

    [Fact]
    public void TypedExpression_ReturnsAStructWithoutLeavingADefaultOnTheStack()
    {
        Assert.Equal(new System.Numerics.BigInteger(5), Call("typedStruct"));
    }

    [Fact]
    public void Ldfld_ReadsTheField()
    {
        var holderType = Fixture.Value.GetTypes().Single(type => type.Name == "Holder");
        var holder = holderType.GetConstructor([typeof(int)])!.Invoke([7]);

        Assert.Equal(7, Call("readValue", holder));
    }

    [Fact]
    public void Ldstr_PushesTheString()
    {
        Assert.Equal("https://example.invalid;hi", Call("greeting"));
    }

    [Fact]
    public void Conv_ConvertsTheValue()
    {
        Assert.Equal(42L, Call("conv", 42));
    }

    [Fact]
    public void MidBodyBlock_FallsThroughToFollowingCode()
    {
        Assert.Equal(16, Call("mid", 10));
    }

    [Fact]
    public void TypedExpression_UsedInArithmetic()
    {
        Assert.Equal(7, Call("useMake"));
    }

    [Fact]
    public void Switch_JumpsToLabels()
    {
        Assert.Equal(1, Call("choose", 0));
        Assert.Equal(2, Call("choose", 1));
        Assert.Equal(3, Call("choose", 2));
        Assert.Equal(10, Call("choose", 9));
    }

    [Fact]
    public void MultipleBlocks_RawNopDoesNotBecomeAnotherBlocksMarker()
    {
        Assert.Equal(5, Call("multipleBlocks"));
    }

    [Fact]
    public void ConditionalBlock_CompilerBranchStillSkipsInlineInstructions()
    {
        Assert.Equal(1, Call("conditionalBlock", false));
        Assert.Equal(5, Call("conditionalBlock", true));
    }

    [Theory]
    [InlineData("frobnicate")]
    [InlineData("ldc.i4.10")]
    [InlineData("123")]
    public void UnknownOpcode_IsReported(string opcode)
    {
        var source = Path.Combine(Path.GetTempPath(), $"inline_il_unknown_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, $$"""
            func f() -> i32
            {
                il {
                    {{opcode}}
                    ret
                }
            }
            func main() { }
            """);

        try
        {
            var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));
            Assert.Contains($"Unknown IL opcode '{opcode}'", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(source);
        }
    }

    [Fact]
    public void LibraryFunctionWithInlineIl_CanBeCalledFromAnotherAssembly()
    {
        var directory = Directory.CreateTempSubdirectory("scc-inline-library-");
        try
        {
            var librarySource = Path.Combine(directory.FullName, "library.scs");
            var consumer = Path.Combine(directory.FullName, "consumer.scs");
            File.WriteAllText(librarySource, "public func twice(x: i32) -> i32 { il { ldarg x; dup; add; ret } }");
            File.WriteAllText(consumer, "import InlineLibrary; func result() -> i32 { return twice(21); } func main() { }");
            var library = CompilerRunner.CompileLibrary(librarySource, "InlineLibrary");
            var compiled = CompilerRunner.Compile(consumer, library, "InlineLibrary", "InlineConsumer");
            Assembly.LoadFrom(library);
            var result = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(compiled))
                .GetMethod("result", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
            Assert.Equal(42, result.Invoke(null, null));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void UndeclaredLabel_IsReported()
    {
        var source = Path.Combine(Path.GetTempPath(), $"inline_il_label_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            func f() -> i32
            {
                il {
                    br missing
                    ldc.i4.1
                    ret
                }
            }
            func main() { }
            """);

        try
        {
            var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));
            Assert.Contains("Inline IL label 'missing' was not declared in this block", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(source);
        }
    }
}
