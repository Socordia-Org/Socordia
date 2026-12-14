using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class ModuleInitializerTests
{
    private static string Fixture(params string[] parts) =>
        Path.Combine([AppContext.BaseDirectory, "Fixtures", .. parts]);

    private static Type Globals(Assembly asm) =>
        asm.GetTypes().Single(type => type.Name == "Globals");

    // The CLI runs the type initializer of `<Module>` at or before the first access to any static member of the
    // module, so both annotated functions run before `main` and in the order they are declared.
    [Fact]
    public void Initializer_RunsBeforeMain_InDeclarationOrder()
    {
        var dll = CompilerRunner.Compile(Fixture("Features", "module-initializer.scs"));

        var output = new StringWriter();
        var original = Console.Out;

        string[] lines;
        Console.SetOut(output);
        try
        {
            var asm = Assembly.LoadFrom(dll);
            Globals(asm).GetMethod("main", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

            // The compiler runs in this process for nothing here, but a parallel test may print; only the markers of
            // this fixture are compared.
            lines =
            [
                .. output.ToString()
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(line => line.StartsWith("MI-", StringComparison.Ordinal))
            ];
        }
        finally
        {
            Console.SetOut(original);
        }

        Assert.Equal(["MI-init1", "MI-init2", "MI-main"], lines);
    }

    // A module initializer is called with no arguments, so it may not declare any.
    [Fact]
    public void Parameter_IsCompilerError()
    {
        var ex = Assert.ThrowsAny<Exception>(
            () => CompilerRunner.Compile(Fixture("Errors", "module-initializer-parameters.scs")));

        Assert.Contains("takes no parameters", ex.Message);
    }

    // Its result would be dropped, so a module initializer returns nothing.
    [Fact]
    public void Result_IsCompilerError()
    {
        var ex = Assert.ThrowsAny<Exception>(
            () => CompilerRunner.Compile(Fixture("Errors", "module-initializer-result.scs")));

        Assert.Contains("returns nothing", ex.Message);
    }
}
