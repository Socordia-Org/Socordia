using Xunit;

namespace CompilerCompatibility.Tests;

// `@StringSyntax` marks a string parameter with the syntax it holds, using the names of the C# `StringSyntaxAttribute`.
public class StringSyntaxTests
{
    private static string? CompileError(string source)
    {
        var file = Path.Combine(Path.GetTempPath(), $"stringsyntax_{Guid.NewGuid():N}.scs");
        File.WriteAllText(file, source);

        try
        {
            CompilerRunner.CompileWith([file]);
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    [Fact]
    public void KnownSyntaxOnAStringParameter_Compiles()
    {
        var error = CompileError("""
            module App;

            func is_match(@StringSyntax("Regex") pattern: string, text: string) -> bool {
                return true;
            }

            func main() { }
            """);

        Assert.Null(error);
    }

    // The mark is emitted as the C# attribute, so a C# caller reads the syntax name from the parameter.
    [Fact]
    public void KnownSyntax_IsEmittedAsTheCSharpAttribute()
    {
        var file = Path.Combine(Path.GetTempPath(), $"stringsyntax_emit_{Guid.NewGuid():N}.scs");
        File.WriteAllText(file, """
            module App;

            public func is_match(@StringSyntax("Regex") pattern: string) -> bool {
                return true;
            }

            func main() { }
            """);

        var dll = CompilerRunner.CompileWith([file]);
        var method = CompilerRunner.ProgramGlobals(System.Reflection.Assembly.LoadFrom(dll))
            .GetMethod("is_match")!;
        var attribute = method.GetParameters()[0].GetCustomAttributesData()
            .Single(data => data.AttributeType.FullName == "System.Diagnostics.CodeAnalysis.StringSyntaxAttribute");

        Assert.Equal("Regex", attribute.ConstructorArguments[0].Value);
    }

    // On a function, the mark goes on the return value, as C# puts it on the return.
    [Fact]
    public void KnownSyntaxOnAStringReturn_IsEmittedOnTheReturnValue()
    {
        var file = Path.Combine(Path.GetTempPath(), $"stringsyntax_ret_{Guid.NewGuid():N}.scs");
        File.WriteAllText(file, """
            module App;

            @StringSyntax("Json")
            public func settings() -> string {
                return "{}";
            }

            func main() { }
            """);

        var dll = CompilerRunner.CompileWith([file]);
        var method = CompilerRunner.ProgramGlobals(System.Reflection.Assembly.LoadFrom(dll))
            .GetMethod("settings")!;
        var attribute = method.ReturnParameter.GetCustomAttributesData()
            .Single(data => data.AttributeType.FullName == "System.Diagnostics.CodeAnalysis.StringSyntaxAttribute");

        Assert.Equal("Json", attribute.ConstructorArguments[0].Value);
    }

    [Fact]
    public void SyntaxOnAFunctionNotReturningString_IsAnError()
    {
        var error = CompileError("""
            module App;

            @StringSyntax("Regex")
            func count() -> i32 {
                return 1;
            }

            func main() { }
            """);

        Assert.Contains("belongs on a parameter or return value of type `string`", error);
    }

    // A string field carries the mark on the field itself, as C# does for its fields.
    [Fact]
    public void KnownSyntaxOnAStringField_IsEmittedOnTheField()
    {
        var file = Path.Combine(Path.GetTempPath(), $"stringsyntax_field_{Guid.NewGuid():N}.scs");
        File.WriteAllText(file, """
            module App;

            public class Config
            {
                @StringSyntax("Json")
                let settings: string;
            }

            func main() { }
            """);

        var dll = CompilerRunner.CompileWith([file]);
        var field = System.Reflection.Assembly.LoadFrom(dll).GetType("App.Config")!.GetField("settings")!;
        var attribute = field.GetCustomAttributesData()
            .Single(data => data.AttributeType.FullName == "System.Diagnostics.CodeAnalysis.StringSyntaxAttribute");

        Assert.Equal("Json", attribute.ConstructorArguments[0].Value);
    }

    // An invalid regex literal is a warning, not an error: the call still compiles.
    [Fact]
    public void InvalidRegexLiteral_IsAWarningAndStillCompiles()
    {
        var error = CompileError("""
            module App;

            func is_match(@StringSyntax("Regex") pattern: string, text: string) -> bool {
                return true;
            }

            func run() -> bool {
                return is_match("(ab", "x");
            }

            func main() { }
            """);

        Assert.Null(error);
    }

    [Fact]
    public void UnknownSyntaxName_IsAnError()
    {
        var error = CompileError("""
            module App;

            func f(@StringSyntax("Nope") pattern: string) { }

            func main() { }
            """);

        Assert.Contains("needs a known syntax name", error);
    }

    [Fact]
    public void SyntaxOnANonStringParameter_IsAnError()
    {
        var error = CompileError("""
            module App;

            func f(@StringSyntax("Regex") count: i32) { }

            func main() { }
            """);

        Assert.Contains("belongs on a parameter of type `string`", error);
    }
}
