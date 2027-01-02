using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `using let resource = value;` keeps an IDisposable binding for the rest of the enclosing block and disposes it
// through normal scope cleanup, including on return and throw.
public class UsingDeclarationTests
{
    private static Assembly Compile(string definitions)
    {
        var source = Path.Combine(Path.GetTempPath(), $"using_decl_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, definitions);
        return Assembly.LoadFrom(CompilerRunner.CompileWith([source]));
    }

    [Fact]
    public void NormalEnd_DisposesTheResource()
    {
        var assembly = Compile("""
            module App;

            public class Resource : System.IDisposable
            {
                constructor() {}

                public func Dispose()
                {
                    throw System.Exception::new("disposed");
                }
            }

            func run()
            {
                using let resource = Resource::new();
            }

            func main() { }
            """);

        var exception = Assert.Throws<TargetInvocationException>(() =>
            CompilerRunner.ProgramGlobals(assembly).GetMethod("run", BindingFlags.Public | BindingFlags.Static)!
                .Invoke(null, null));

        Assert.Contains("disposed", exception.InnerException?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Return_DisposesBeforeTheCallerContinues()
    {
        var assembly = Compile("""
            module App;

            public class Resource : System.IDisposable
            {
                constructor() {}

                public func Dispose()
                {
                    throw System.Exception::new("disposed on return");
                }
            }

            func run() -> i32
            {
                using let resource = Resource::new();
                return 7;
            }

            func main() { }
            """);

        var exception = Assert.Throws<TargetInvocationException>(() =>
            CompilerRunner.ProgramGlobals(assembly).GetMethod("run", BindingFlags.Public | BindingFlags.Static)!
                .Invoke(null, null));

        Assert.Contains("disposed on return", exception.InnerException?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void None_DoesNotDispose()
    {
        var assembly = Compile("""
            module App;

            public class Resource : System.IDisposable
            {
                constructor() {}
                public func Dispose() { throw System.Exception::new("must not run"); }
            }

            func run() -> i32
            {
                using let resource: Resource = none;
                return 7;
            }

            func main() { }
            """);

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("run", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(7, result);
    }

    [Fact]
    public void NonDisposableValue_IsAnError()
    {
        var source = Path.Combine(Path.GetTempPath(), $"using_bad_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            module App;

            public class Resource
            {
                constructor() {}
            }

            func run()
            {
                using let resource = Resource::new();
            }

            func main() { }
            """);

        var exception = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("System.IDisposable", exception.Message, StringComparison.Ordinal);
    }
}
