using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Lambdas that capture nothing are static methods of one generated type per namespace. A lambda that captures a
// variable keeps its own closure class.
public class SharedClosureTypeTests
{
    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"closure_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);

        return path;
    }

    private static Assembly Build(string text, string rootNamespace)
    {
        var dll = CompilerRunner.CompileWith([Source(text)], "--root-namespace", rootNamespace);

        return Assembly.LoadFrom(dll);
    }

    [Fact]
    public void LambdasWithoutCaptures_ShareOneGeneratedType()
    {
        var assembly = Build("""
            import System;

            public func first() -> Func<i32, i32> { return (x: i32) => x + 1; }
            public func second() -> Func<i32, i32> { return (x: i32) => x * x; }
            func main() { }
            """, "SharedOut");

        var shared = assembly.GetTypes().Where(type => type.Name == "SharedOutClosures").ToList();

        Assert.Single(shared);
        Assert.Equal(2, shared[0].GetMethods(BindingFlags.Public | BindingFlags.Static).Count(method => method.Name.StartsWith("<lambda>", StringComparison.Ordinal)));
        Assert.DoesNotContain(assembly.GetTypes(), type => type.Name.StartsWith("<closure>", StringComparison.Ordinal));
    }

    // Each module has its own shared type, named after its assembly, so lambdas of two modules do not share one.
    [Fact]
    public void LambdasOfDifferentModules_UseDifferentSharedTypes()
    {
        var first = Build("""
            import System;

            public func make() -> Func<i32, i32> { return (x: i32) => x + 1; }
            func main() { }
            """, "FirstModuleOut");

        var second = Build("""
            import System;

            public func make() -> Func<i32, i32> { return (x: i32) => x + 2; }
            func main() { }
            """, "SecondModuleOut");

        Assert.Single(first.GetTypes(), type => type.Name == "FirstModuleOutClosures");
        Assert.Single(second.GetTypes(), type => type.Name == "SecondModuleOutClosures");
    }

    // A delegate bound to a shared static method still runs its body when it is called.
    [Fact]
    public void SharedLambda_DelegateInvocation_RunsTheBody()
    {
        var assembly = Build("""
            import System;

            public func make() -> Func<i32, i32> { return (x: i32) => x * x; }

            func squareOfFive() -> i32 {
                let square = make();
                return square(5);
            }
            func main() { }
            """, "InvokeOut");

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("squareOfFive", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(25, result);
    }

    [Fact]
    public void LambdaWithCapture_KeepsItsOwnClosureClass()
    {
        var assembly = Build("""
            import System;

            public func adder() -> Func<i32, i32> {
                let offset: i32 = 10;
                return (x: i32) => x + offset;
            }
            func main() { }
            """, "CaptureOut");

        var closures = assembly.GetTypes().Where(type => type.Name.StartsWith("<closure>", StringComparison.Ordinal)).ToList();

        Assert.Single(closures);
        Assert.Empty(closures[0].GetMethods(BindingFlags.Public | BindingFlags.Static).Where(method => method.Name.StartsWith("<lambda>", StringComparison.Ordinal)));
    }
}
