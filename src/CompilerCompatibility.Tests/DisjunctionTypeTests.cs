using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A value of a member type returned from a function that declares a disjunction is wrapped in the anonymous union, and
// its `Value` holds the member again.
public class DisjunctionTypeTests
{
    private static readonly string Mixin =
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Socordia.Base", "Mixins", "Deconstruct.scs");

    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Statements", "disjunction.scs"),
            Mixin
        ], "--root-namespace", "DisjunctionTestOut")));

    [Fact]
    public void MemberValue_IsWrappedInTheUnion_AndHoldsTheMember()
    {
        var union = CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod("make", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        var content = union.GetType().GetProperty("Value")?.GetValue(union)
            ?? union.GetType().GetMethod("get_Value")!.Invoke(union, null);

        Assert.Equal(7, content);
    }

    // A variable of a disjunction type takes a member value the same way a return does, and holds it.
    [Fact]
    public void MemberValue_InAVariableOfTheUnionType_IsHeld()
    {
        var union = CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod("holdInVariable", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        var content = union.GetType().GetMethod("get_Value")!.Invoke(union, null);

        Assert.Equal(7, content);
    }

    [Fact]
    public void MemberValue_UsingAnAlias_IsWrappedInTheUnion_AndHoldsTheMember()
    {
        var union = CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod("makeAliased", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        var content = union.GetType().GetMethod("get_Value")!.Invoke(union, null);

        Assert.Equal(7, content);
    }
}