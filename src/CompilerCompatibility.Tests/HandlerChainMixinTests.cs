using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// HandlerChain runs handlers by priority and distinguishes a handled Option value from an unhandled None.
public class HandlerChainMixinTests
{
    [Fact]
    public void LowerPriorityRunsFirstAndStopsAtSome()
    {
        var source = Path.Combine(Path.GetTempPath(), $"handler_chain_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            import System;

            class Importer includes HandlerChain<string, i32>
            {
            }

            func call() -> i32
            {
                let chain = Importer::new();
                chain.AddHandler(20, (value: string) => Option<i32>::None());
                chain.AddHandler(10, (value: string) => Option<i32>::Some(42));

                let outcome = chain.TryHandle("file");
                if (outcome.IsSome())
                {
                    return outcome.Unwrap();
                }
                return -1;
            }

            func main() { }
            """);

        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([source, .. CompilerRunner.BaseMixinSources]));
        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("call", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(42, result);
    }

    [Fact]
    public void NoHandlerHandlesRequest_ReturnsNone()
    {
        var source = Path.Combine(Path.GetTempPath(), $"handler_chain_none_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            class Importer includes HandlerChain<string, i32>
            {
            }

            func call() -> bool
            {
                let chain = Importer::new();
                chain.AddHandler(10, (value: string) => Option<i32>::None());
                return chain.TryHandle("missing").IsSome();
            }

            func main() { }
            """);

        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([source, .. CompilerRunner.BaseMixinSources]));
        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("call", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(false, result);
    }
}
