using Xunit;

namespace CompilerCompatibility.Tests;

// `name: value` in a call names the parameter an argument binds to. Binding the names to parameters is not implemented yet,
// so a call that uses one is reported at the argument rather than failing in code generation.
public class NamedArgumentTests
{
    [Fact]
    public void NamedArgument_IsReportedAtTheArgument()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "named-argument.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("Named argument 'host' is not supported yet", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PositionalCall_StillCompiles()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "positional-call.scs");
        var dll = CompilerRunner.Compile(source, null, null, "PositionalCallOut");

        Assert.True(File.Exists(dll));
    }
}
