using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class CallerInfoTests
{
    private static Type CompileGlobals()
    {
        var dll = CompilerRunner.CompileLibrary(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CallerInfo",
            "caller-info.scs"));

        return CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));
    }

    private static Type CompileCallerName()
    {
        var dll = CompilerRunner.CompileLibrary(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CallerInfo",
            "caller-name.scs"));

        return CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));
    }

    // `@CallerArgumentName` is Socordia metadata, so the filled name survives a reference: a program that calls a function
    // of a referenced library gets the name written at its own call site.
    [Fact]
    public void CallerArgumentName_RoundTripsAcrossAnAssemblyReference()
    {
        var library = Path.Combine(Path.GetTempPath(), $"caller_lib_{Guid.NewGuid():N}.scs");
        File.WriteAllText(library, """
            module Lib;

            public func report(value: i32, @CallerArgumentName("value") name: string = "") -> string
            {
                return name;
            }
            """);
        var libraryDll = CompilerRunner.CompileWith([library], "--output-type", "Library", "--root-namespace", "CallerLib");

        var program = Path.Combine(Path.GetTempPath(), $"caller_app_{Guid.NewGuid():N}.scs");
        File.WriteAllText(program, """
            module App;

            import Lib;

            func main() { }

            public func named() -> string
            {
                let invoice_total = 3;
                return report(invoice_total);
            }
            """);
        var dll = CompilerRunner.CompileWith([program], "--reference", libraryDll, "--root-namespace", "CallerApp");

        // The library has to be loaded before the program calls into it, so the reference resolves at run time.
        Assembly.LoadFrom(libraryDll);
        var globals = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));
        var result = globals.GetMethod("named", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal("invoice_total", result);
    }

    // `@CallerArgumentExpression` is the .NET convention: a C# method takes the caller's argument text, and a Socordia
    // call site fills it with the expression it wrote.
    [Fact]
    public void CallerArgumentExpression_FillsACSharpParameterFromTheCallSite()
    {
        var csharp = Path.Combine(AppContext.BaseDirectory, "CSharpSource.dll");
        var program = Path.Combine(Path.GetTempPath(), $"caller_csharp_{Guid.NewGuid():N}.scs");
        File.WriteAllText(program, """
            module App;

            import CSharpSource;

            func main() { }

            public func described() -> string
            {
                let source = Source::new();
                return source.Describe(1 + 2);
            }
            """);
        var dll = CompilerRunner.CompileWith([program], "--reference", csharp, "--root-namespace", "CallerCSharp");

        Assembly.LoadFrom(csharp);
        var globals = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));
        var result = globals.GetMethod("described", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal("1 + 2", result);
    }

    // Compiles a small library from source and returns the compiler's error text, or null when it compiles.
    private static string? CompileError(string source)
    {
        var path = Path.Combine(Path.GetTempPath(), $"caller_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, "import System.Runtime.CompilerServices;\n" + source);
        try
        {
            CompilerRunner.CompileLibrary(path);
            return null;
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }
        finally
        {
            File.Delete(path);
        }
    }

    // A name that matches no parameter of the signature is reported at the attribute.
    [Fact]
    public void UnknownParameterNameIsRejected()
    {
        var error = CompileError("func f(value: i32, @CallerArgumentExpression(\"missing\") expression: string = \"\") -> string { return expression; }");

        Assert.NotNull(error);
        Assert.Contains("names 'missing', but this function has no such parameter", error);
    }

    // The text can only be stored in a string, so another type is rejected.
    [Fact]
    public void NonStringParameterIsRejected()
    {
        var error = CompileError("func f(value: i32, @CallerArgumentExpression(\"value\") expression: i32 = 0) -> i32 { return expression; }");

        Assert.NotNull(error);
        Assert.Contains("can only be used on a parameter of type string", error);
    }

    // A parameter that has no default cannot be left out, so the caller text would never be used.
    [Fact]
    public void RequiredParameterIsRejected()
    {
        var error = CompileError("func f(value: i32, @CallerArgumentExpression(\"value\") expression: string) -> string { return expression; }");

        Assert.NotNull(error);
        Assert.Contains("needs an optional parameter", error);
    }

    // The attribute takes the parameter name as a string literal, not an expression.
    [Fact]
    public void NonLiteralNameIsRejected()
    {
        var error = CompileError("func f(value: i32, @CallerArgumentExpression(1) expression: string = \"\") -> string { return expression; }");

        Assert.NotNull(error);
        Assert.Contains("takes the name of a parameter as a string literal", error);
    }

    private static string Invoke(Type globals, string function, params object[] args)
    {
        var method = globals.GetMethod(function, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        return (string)method.Invoke(null, args)!;
    }

    // A positional argument that is left out of the call contributes the text the caller wrote for it.
    [Fact]
    public void OmittedArgumentTakesTheTextOfTheCallersExpression()
    {
        var globals = CompileGlobals();

        Assert.Equal("total > limit", Invoke(globals, "fromComparison", 3, 2));
        Assert.Equal("first + second", Invoke(globals, "fromSum", 1, 2));
    }

    // A named argument is matched by its name, and its text is the value it was written with, without the name.
    [Fact]
    public void NamedArgumentTakesItsValueText()
    {
        var globals = CompileGlobals();

        Assert.Equal("1 + 2", Invoke(globals, "fromNamed"));
    }

    // `@CallerArgumentName` takes the written name of a plain identifier.
    [Fact]
    public void CallerArgumentNameTakesTheIdentifierName()
    {
        var globals = CompileCallerName();

        Assert.Equal("invoice_total", Invoke(globals, "fromIdentifier", 3));
    }

    // The name of a direct member access is its last member, such as `Total` in `order.Total`.
    [Fact]
    public void CallerArgumentNameTakesTheLastMemberOfAFieldAccess()
    {
        var globals = CompileCallerName();

        Assert.Equal("order", Invoke(globals, "fromField", 3));
    }

    // An expression has no name, so the parameter keeps its default.
    [Fact]
    public void CallerArgumentNameIsEmptyForAnExpression()
    {
        var globals = CompileCallerName();

        Assert.Equal("", Invoke(globals, "fromSum", 1, 2));
    }

    // An instance or static member that leaves out a parameter with a default is found, and the default is used.
    [Fact]
    public void MemberWithOmittedDefaultIsFoundAndUsesItsDefault()
    {
        var dll = CompilerRunner.CompileLibrary(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CallerInfo",
            "omitted-default.scs"));
        var globals = CompilerRunner.ProgramGlobals(Assembly.LoadFrom(dll));

        Assert.Equal("none", Invoke(globals, "fromInstance", 3));
        Assert.Equal("static", Invoke(globals, "fromStatic", 3));
    }

    // A value the caller passes explicitly wins over the text of the argument.
    [Fact]
    public void ExplicitValueOverridesTheCallerText()
    {
        var globals = CompileGlobals();

        Assert.Equal("given", Invoke(globals, "explicitText"));
    }
}
