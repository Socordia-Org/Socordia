using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A block macro with a `lambda` parameter passes its trailing block to a library function as a lambda. These tests run
// the compiled program, so they show what the lambda does at run time, not only how the call expands.
public sealed class BlockMacroLambdaTests
{
    private const string Definitions = """
        module App;

        import System;

        macro retry(n: i32, body: lambda) {
            <[ run($n, $body); ]>;
        }

        func run(n: i32, f: Func<i32>): i32 {
            let mut result = 0;
            for i in 0..<n {
                result = f();
            }
            return result;
        }

        func early(): i32 {
            let v = #retry(2) { return 7; };
            return v + 1;
        }

        func counter(): i32 {
            let mut calls = 0;
            let v = #retry(3) { calls = calls + 1; return calls; };
            let scaled = v * 10;
            return scaled + calls;
        }

        func fresh(): i32 {
            let mut total = 0;
            for i in 0..<2 {
                total = total + #retry(1) { let x = i + 1; return x; };
            }
            return total;
        }

        func main() { }
        """;

    private static readonly Lazy<Type> Globals = new(() =>
    {
        var source = Path.Combine(Path.GetTempPath(), $"blocklambda_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, Definitions);

        var dll = CompilerRunner.CompileWith([source, .. CompilerRunner.BaseLibrarySources]);
        return CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));
    });

    private static int Call(string name) =>
        (int)Globals.Value.GetMethod(name)!.Invoke(null, [])!;

    // `return` inside the block leaves the lambda only: the value goes to `run`, and `early` still adds one to it.
    [Fact]
    public void Return_InsideBlock_LeavesOnlyTheLambda()
    {
        Assert.Equal(8, Call("early"));
    }

    // The helper calls the lambda three times, so the block runs three times, and each run changes the same variable.
    [Fact]
    public void Block_RunsOnlyAsOftenAsTheLibraryCallsIt()
    {
        Assert.Equal(33, Call("counter"));
    }

    // Each run of the block gets its own bindings, so the `let x` inside the lambda does not clash between calls.
    [Fact]
    public void Block_LocalBindings_AreFreshPerCall()
    {
        Assert.Equal(3, Call("fresh"));
    }
}
