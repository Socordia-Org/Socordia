using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// The logical operators, the conditional and the conversion in an expression tree produce the values of the operators.
public class ExpressionOperatorTests
{
    private static readonly Lazy<Type> Globals = new(() =>
        CompilerRunner.ProgramGlobals(Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-operators.scs")],
            "--lang-version", "experimental", "--root-namespace", "ExpressionOperatorsOut"))));

    private static object? Call(string name, params object[] arguments) =>
        Globals.Value.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, arguments);

    [Fact]
    public void AndAlso_IsTrueOnlyWhenBothHold() => Assert.Equal(true, Call("logicalAnd"));

    [Fact]
    public void OrElse_IsTrueWhenEitherHolds() => Assert.Equal(true, Call("logicalOr"));

    [Fact]
    public void Not_NegatesTheBoolean() => Assert.Equal(false, Call("logicalNot"));

    [Fact]
    public void Condition_PicksTheBranchTheTestSelects() => Assert.Equal(30, Call("conditional"));

    [Fact]
    public void Convert_ChangesTheType() => Assert.Equal(7L, Call("conversion"));

    // An assignment in a tree writes the shared variable, so the enclosing function reads the value the tree wrote.
    [Fact]
    public void Assign_WritesTheSharedVariable() => Assert.Equal(9, Call("assignsCaptured"));

    // A field read on a parameter is a PropertyOrField node, so the tree reads the field of the object it is given.
    [Fact]
    public void MemberAccess_ReadsTheFieldOfTheParameter() => Assert.Equal(7, Call("readsField"));

    // A mutable array literal is a NewArrayInit node, so the tree builds a CLR array with the elements.
    [Fact]
    public void NewArrayInit_BuildsAMutableArray() => Assert.Equal(new[] { 1, 2, 3 }, Call("arrayLiteral"));

}
