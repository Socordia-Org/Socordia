using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A lambda reads a parameter of the enclosing function. The parameter is shared with the lambda, so the lambda sees the
// value the parameter had when the delegate was created.
public class ParameterCaptureTests
{
    // The standard tags such as `even` come from the base library, which a program references.
    private static readonly Lazy<string> BaseLibrary = new(() =>
        CompilerRunner.CompileWith(CompilerRunner.BaseLibrarySources, "--root-namespace", "Socordia.Base",
            "--output-type", "Library"));

    private static Assembly Build(string text, string rootNamespace)
    {
        var path = Path.Combine(Path.GetTempPath(), $"capture_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);

        return Assembly.LoadFrom(CompilerRunner.CompileWith([path], "--reference", BaseLibrary.Value,
            "--root-namespace", rootNamespace));
    }

    private static object? Call(Assembly assembly, string name, params object[] arguments) =>
        CompilerRunner.ProgramGlobals(assembly)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, arguments);

    [Fact]
    public void LambdaReadingAParameter_SeesTheArgument()
    {
        var assembly = Build("""
            import System;

            public func adder(offset: i32) -> Func<i32, i32> {
                return (x: i32) => x + offset;
            }

            public func run(offset: i32) -> i32 {
                let add = adder(offset);
                return add(5);
            }
            func main() { }
            """, "ParamCaptureOut");

        Assert.Equal(15, Call(assembly, "run", 10));
    }

    // A captured parameter keeps its type tag, so an odd value is still rejected when the function is called.
    [Fact]
    public void CapturedParameter_KeepsItsTag()
    {
        var assembly = Build("""
            import System;

            public func readEven(n: even i32) -> Func<i32> {
                return () => n;
            }
            func main() { }
            """, "TaggedCaptureOut");

        var readEven = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("readEven", BindingFlags.Public | BindingFlags.Static)!;

        var thrown = Assert.Throws<TargetInvocationException>(() => readEven.Invoke(null, [3]));
        Assert.IsType<ArgumentException>(thrown.InnerException);
    }

    [Fact]
    public void LambdaReadingAMutableParameter_SeesItsLatestValue()
    {
        var assembly = Build("""
            import System;

            public func readLater(mut value: i32) -> i32 {
                let read: Func<i32> = () => value;
                value = 25;
                return read();
            }
            func main() { }
            """, "MutParamCaptureOut");

        Assert.Equal(25, Call(assembly, "readLater", 10));
    }
}
