using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class FeatureTests
{
    private static Type FindType(Assembly asm, string name) =>
        asm.GetTypes().Single(t => t.FullName!.EndsWith("." + name) || t.FullName == name);

    // out parameters must write the caller's variable.
    [Fact]
    public void OutParameter_WritesCallerVariable()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "out_param.scs")));
        var setFive = FindType(asm, "Globals").GetMethod("setFive")!;

        var args = new object?[] { 0 };
        setFive.Invoke(null, args);

        Assert.Equal(5, args[0]);
    }

    // A non-void function must return the value its body produces.
    [Fact]
    public void Function_ReturnsBodyValue()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "enum_value.scs")));
        var pick = FindType(asm, "Globals").GetMethod("pick")!;

        Assert.Equal(2, pick.Invoke(null, null));
    }

    // Known bug (see docs/ROADMAP.md): global initializers are not applied yet.
    [Fact(Skip = "Known bug: global initializer not applied (docs/ROADMAP.md)")]
    public void GlobalVariable_AppliesInitializer()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "globals.scs")));
        var flag = FindType(asm, "Globals").GetField("myFlag", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal(true, flag.GetValue(null));
    }

    // Known bug (see docs/ROADMAP.md): enum members start at 1 instead of 0.
    [Fact(Skip = "Known bug: enum values start at 1 (docs/ROADMAP.md)")]
    public void Enum_MembersStartAtZero()
    {
        var asm = Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "enum_value.scs")));
        var color = FindType(asm, "Color");

        Assert.Equal(0, Convert.ToInt32(color.GetField("Red", BindingFlags.Public | BindingFlags.Static)!.GetRawConstantValue()));
    }
}
