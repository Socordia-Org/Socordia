using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Functions, constructors and properties written directly in a class or struct body belong to that type.
public class TypeBodyMemberTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "type-body-members.scs"),
            null, null, "TypeBodyMemberTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void ClassBodyMembers_AreDeclaredOnTheClass()
    {
        Assert.Equal(25, Call("counterValue"));
    }

    [Fact]
    public void StructBodyMembers_AreDeclaredOnTheStruct()
    {
        Assert.Equal(9, Call("pointSum"));
    }
}
