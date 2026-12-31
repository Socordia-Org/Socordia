using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `(x: 1, y: 2)` names the elements of a tuple, so `point.x` reads the element that has that name.
public class NamedTupleElementTests
{
    private static readonly Lazy<Assembly> Fixture = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "named-tuple-elements.scs"))));

    private static object? Call(string name) => CompilerRunner.ProgramGlobals(Fixture.Value)
        .GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
        .Invoke(null, null);

    [Fact]
    public void NamedElement_ReadsTheElementWithThatName()
    {
        Assert.Equal(3, Call("sumOfNamedElements"));
    }

    [Fact]
    public void NamedElement_ReadsTheLastElementByItsName()
    {
        Assert.Equal(9, Call("firstNamedElement"));
    }

    [Fact]
    public void NamedParameter_ReadsElementsByName()
    {
        Assert.Equal(6, Call("parameterFromCaller"));
    }

    [Fact]
    public void NamedReturnValue_ReadsElementsByName()
    {
        Assert.Equal(5, Call("readReturnedElement"));
    }

    [Fact]
    public void NamedField_ReadsElementsByName()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "named-tuple-field.scs");
        var assembly = Assembly.LoadFrom(CompilerRunner.Compile(source));

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("fieldDifference", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(6, result);
    }

    [Fact]
    public void NamedReturnValue_CarriesTupleElementNamesAttribute()
    {
        var method = CompilerRunner.ProgramGlobals(Fixture.Value)
            .GetMethod("makePoint", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        var attribute = method.ReturnParameter.GetCustomAttributes(
                typeof(System.Runtime.CompilerServices.TupleElementNamesAttribute), false)
            .Cast<System.Runtime.CompilerServices.TupleElementNamesAttribute>()
            .Single();

        Assert.Equal(new[] { "x", "y" }, attribute.TransformNames);
    }

    [Fact]
    public void ImportedNamedReturnValue_ReadsElementsByName()
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "named-tuple-library.scs"), "NtLib");
        var consumer = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "named-tuple-consumer.scs");
        // The consumer binds `made.x` and `made.y` only because the imported return value names its elements. Without
        // the names the access does not compile, so a successful compile shows the names were read.
        var dll = CompilerRunner.Compile(consumer, library, "NtLib", "NtConsumerOut");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void ImportedNamedField_ReadsElementsByName()
    {
        // The consumer reads `holder.Pair.x`, which only compiles when the imported field carries its element names.
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "named-tuple-field-library.scs"), "NtFieldLib");
        var consumer = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "named-tuple-field-consumer.scs");
        var dll = CompilerRunner.Compile(consumer, library, "NtFieldLib", "NtFieldConsumerOut");

        Assert.True(File.Exists(dll));
    }

    [Fact]
    public void UnnamedImportedTuple_HasNoElementNames()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "named-tuple-unnamed-import.scs");
        Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));
    }

    [Fact]
    public void ImportedNamedParameter_MatchingNames_CompilesAndRuns()
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "named-tuple-param-library.scs"),
            "NtParamLib");
        var consumer = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference",
            "named-tuple-param-consumer.scs");
        var dll = CompilerRunner.Compile(consumer, library, "NtParamLib", "NtParamOkOut");
        Assembly.LoadFrom(library);

        Assert.Equal(11, Call(Assembly.LoadFrom(dll), "sum"));
    }

    [Fact]
    public void ImportedNamedParameter_MismatchedNames_IsReported()
    {
        var library = CompilerRunner.CompileLibrary(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference", "named-tuple-param-library.scs"),
            "NtParamLib");
        var consumer = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference",
            "named-tuple-param-mismatch-consumer.scs");
        var ex = Assert.ThrowsAny<Exception>(() =>
            CompilerRunner.Compile(consumer, library, "NtParamLib", "NtParamBadOut"));

        Assert.Contains("do not match the declared names", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamedTupleArgument_WithMatchingNames_Compiles()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "named-tuple-argument.scs");
        var assembly = Assembly.LoadFrom(CompilerRunner.Compile(source));

        Assert.Equal(5, Call(assembly, "argumentSum"));
    }

    private static object? Call(Assembly assembly, string name) => CompilerRunner.ProgramGlobals(assembly)
        .GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
        .Invoke(null, null);

    [Fact]
    public void NamedTupleArgument_WithOtherNames_IsReported()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "named-tuple-argument-mismatch.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("do not match", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamedTupleLiteral_WithOtherNames_IsReported()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "named-tuple-mismatch.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));

        Assert.Contains("do not match the declared names", ex.Message, StringComparison.Ordinal);
    }
}
