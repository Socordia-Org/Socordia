using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `name: value` in a call binds the argument to the parameter of that name, so the arguments may be written in any order.
public class NamedArgumentTests
{
    private static readonly Lazy<Assembly> Comprehensive = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "named-argument-comprehensive.scs"))));

    private static readonly Lazy<Assembly> Bcl = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "named-argument-bcl.scs"))));

    private static object? Call(Assembly assembly, string name) => CompilerRunner.ProgramGlobals(assembly)
        .GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
        .Invoke(null, null);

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
    public void NamedArgument_OmittedParameterBeforeAGivenOne_UsesTheDefault()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "named-argument-gap.scs");
        var dll = CompilerRunner.Compile(source, null, null, "NamedArgumentGapOut");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void PositionalCall_StillCompiles()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "positional-call.scs");
        var dll = CompilerRunner.Compile(source, null, null, "PositionalCallOut");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void NamedArguments_BindByOverloadAndEvaluateInSourceOrder()
    {
        Assert.Equal(123, Call(Comprehensive.Value, "probeReorder"));
        Assert.Equal(31323, Call(Comprehensive.Value, "probeSourceOrder"));
    }

    [Fact]
    public void NamedArguments_UseDefaultsForGapsAndSelectTheFittingOverload()
    {
        Assert.Equal(3, Call(Comprehensive.Value, "probeGap"));
        Assert.Equal(2, Call(Comprehensive.Value, "probeOverload"));
    }

    [Fact]
    public void NamedArguments_PassTheWholeParamsArrayAndInferGenerics()
    {
        Assert.Equal(46, Call(Comprehensive.Value, "probeParamsArray"));
        Assert.Equal(9, Call(Comprehensive.Value, "probeGeneric"));
    }

    [Fact]
    public void NamedArguments_WorkOnConstructorsAndInstanceMethods()
    {
        Assert.Equal(21, Call(Comprehensive.Value, "probeInstance"));
    }

    [Fact]
    public void NamedArguments_WorkOnImportedRuntimeMembers()
    {
        Assert.Equal("ok", Call(Bcl.Value, "probeStringBuilder"));
    }

    [Fact]
    public void NamedArgument_ImportedOptionalParameterUsesItsDefault()
    {
        var csharp = Path.Combine(AppContext.BaseDirectory, "CSharpSource.dll");
        var dll = CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "named-argument-csharp.scs")],
            "--output-type", "Library", "--reference", csharp);
        var assembly = Assembly.LoadFrom(dll);

        Assert.Equal(12, Call(assembly, "run"));
    }

    [Fact]
    public void NamedArgument_DuplicateParameter_IsReported()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "named-argument-duplicate.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("Parameter 'host' is already given", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamedArgument_MissingRequiredParameter_IsReported()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "named-argument-missing.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("Missing required argument 'timeout'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamedArgument_PositionalAfterNamed_IsReported()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "named-argument-positional-after.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("A positional argument cannot follow a named argument", ex.Message, StringComparison.Ordinal);
    }
}
