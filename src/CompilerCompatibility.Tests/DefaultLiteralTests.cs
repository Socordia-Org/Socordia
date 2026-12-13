using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `default` stands in for the zeroed value of a type. Without a type it takes the one of the place it is stored in.
public class DefaultLiteralTests
{
    private static Type Globals()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "default-literal.scs"));

        return Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Globals");
    }

    private static int Call(Type globals, string name) =>
        (int)globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;

    // The declared type and the return type of a function both give `default` the type it needs.
    [Fact]
    public void DefaultWithoutAType_TakesTheTypeItIsStoredIn()
    {
        var globals = Globals();

        Assert.Equal(0, Call(globals, "fromDeclaredType"));
        Assert.Equal(0, Call(globals, "fromReturnType"));
    }

    [Fact]
    public void DefaultWithAType_IsTheZeroedValue()
    {
        Assert.Equal(3, Call(Globals(), "withTypedDefault"));
    }

    // A struct is a type as well, so `default(Pair)` compiles instead of failing on the missing type.
    [Fact]
    public void DefaultOfAStruct_Compiles()
    {
        Assert.Equal(1, Call(Globals(), "typedStructDefault"));
    }
}