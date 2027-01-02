using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Expression-bodied functions use `=>` after the signature and lower as a return of their single expression.
public class ExpressionBodiedFunctionTests
{
    private static Assembly Compile(string sourceText)
    {
        var source = Path.Combine(Path.GetTempPath(), $"expression_body_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, sourceText);
        return Assembly.LoadFrom(CompilerRunner.CompileWith([source]));
    }

    [Fact]
    public void ValueFunction_ReturnsTheExpression()
    {
        var assembly = Compile("""
            func increment(x: i32) -> i32 => x + 1;

            func call() -> i32
            {
                return increment(41);
            }

            func main() { }
            """);

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("call", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(42, result);
    }

    [Fact]
    public void NoneFunction_EvaluatesTheExpressionForItsEffect()
    {
        var assembly = Compile("""
            func show() -> none => mark();

            public func mark() -> i32
            {
                return 42;
            }

            func call() -> i32
            {
                show();
                return mark();
            }

            func main() { }
            """);

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("call", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(42, result);
    }

    [Fact]
    public void ExpressionTypeMismatch_IsAnError()
    {
        var source = Path.Combine(Path.GetTempPath(), $"expression_body_bad_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            func bad() -> i32 => "wrong";
            func main() { }
            """);

        var exception = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("Type mismatch", exception.Message, StringComparison.Ordinal);
    }
}
