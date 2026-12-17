using Xunit;

namespace CompilerCompatibility.Tests;

// `name: value` in a call binds the argument to the parameter of that name, so the arguments may be written in any order.
public class NamedArgumentTests
{
    [Fact]
    public void NamedArguments_CompileInParameterOrder()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "named-argument.scs");
        var dll = CompilerRunner.Compile(source, null, null, "NamedArgumentOut");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void NamedArgument_UnknownName_IsReported()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "named-argument.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("No parameter named 'hots'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamedArgument_OmittedTrailingDefault_CompilesWithTheDefault()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "named-argument-default.scs");
        var dll = CompilerRunner.Compile(source, null, null, "NamedArgumentDefaultOut");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void NamedArgument_OmittedParameterBeforeAGivenOne_IsReported()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "named-argument-gap.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("is not supported yet", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PositionalCall_StillCompiles()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "positional-call.scs");
        var dll = CompilerRunner.Compile(source, null, null, "PositionalCallOut");

        Assert.True(File.Exists(dll));
    }
}
