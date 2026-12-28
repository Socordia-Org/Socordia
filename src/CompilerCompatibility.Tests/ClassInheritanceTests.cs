using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A class inherits the fields and members of its base class, including a generic base, and its constructor calls the
// base constructor.
public class ClassInheritanceTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "class-inheritance.scs"),
            null, null, "ClassInheritanceTestOut")));

    private static object? Call(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void InheritedFieldAndMethod_AreAvailableOnTheDerivedClass()
    {
        Assert.Equal("inherited", Call("inheritedValue"));
        Assert.Equal("called", Call("inheritedMethod"));
    }

    [Fact]
    public void GeneratedConstructor_InitializesBaseAndOwnFields()
    {
        Assert.Equal("base:label", Call("derivedFields"));
    }

    [Fact]
    public void WrittenConstructor_CallsTheBaseConstructor()
    {
        Assert.Equal("written:named", Call("writtenDerivedConstructor"));
    }

    [Fact]
    public void BaseArgumentsInHeader_PassThroughToTheBaseConstructor()
    {
        Assert.Equal("from header", Call("headerBaseArguments"));
    }

    [Fact]
    public void WrittenConstructorWithHeaderBaseArguments_PassesThemToTheBase()
    {
        Assert.Equal("written header:own", Call("writtenHeaderBaseArguments"));
    }
}
