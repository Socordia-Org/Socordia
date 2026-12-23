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

    [Fact]
    public void ToString_GoesToTheHeldValue()
    {
        var union = CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod("make", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        var toString = union.GetType().GetMethod("ToString",
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.NotNull(toString);
        Assert.Equal("7", toString!.Invoke(union, null));
    }

    [Fact]
    public void GetHashCode_GoesToTheHeldValue()
    {
        var union = CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod("make", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        var getHashCode = union.GetType().GetMethod("GetHashCode",
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.NotNull(getHashCode);
        Assert.Equal(7.GetHashCode(), getHashCode!.Invoke(union, null));
    }

    [Fact]
    public void MemberValue_PassedToADisjunctionParameter_IsWrapped()
    {
        var union = Invoke("passThroughParameter");
        Assert.Equal(7, ValueOf(union));
    }

    [Fact]
    public void MemberValue_PassedToAParamsDisjunctionParameter_IsWrapped()
    {
        var union = Invoke("passThroughParams");
        Assert.Equal(7, ValueOf(union));
    }

    [Fact]
    public void GenericTypeArgument_WithADisjunction_AcceptsAMemberValue()
    {
        var union = Invoke("passThroughGenericTypeArgument");
        Assert.Equal(7, ValueOf(union));
    }

    [Fact]
    public void ExplicitGenericTypeArgument_WithADisjunction_WrapsAMemberValue()
    {
        var union = Invoke("passThroughGeneric");
        Assert.Equal(7, ValueOf(union));
    }

    [Fact]
    public void MemberValue_ReturnedAsANestedDisjunction_IsWrappedTwice()
    {
        var outer = Invoke("nested");
        var inner = ValueOf(outer);

        Assert.NotEqual(7, inner);
        Assert.Equal(7, ValueOf(inner!));
    }

    [Fact]
    public void MemberValue_PassedToANestedDisjunctionParameter_IsWrappedTwice()
    {
        var outer = Invoke("passThroughNested");
        var inner = ValueOf(outer);

        Assert.Equal(7, ValueOf(inner!));
    }

    [Fact]
    public void OuterMemberValue_OfANestedDisjunction_IsHeldDirectly()
    {
        var outer = Invoke("nestedBool");
        Assert.Equal(true, ValueOf(outer));
    }

    private static object Invoke(string method) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(method, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

    private static object? ValueOf(object value) =>
        value.GetType().GetMethod("get_Value")!.Invoke(value, null);
}