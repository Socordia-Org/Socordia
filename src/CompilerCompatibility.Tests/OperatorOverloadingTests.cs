using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class OperatorOverloadingTests
{
    // An operator is written with a readable name, but the runtime looks for the CIL name. The declaration has to
    // become a static special-name method, otherwise neither `+` nor the compiler's own lookup finds it.
    [Fact]
    public void Operator_IsEmittedUnderItsCilName()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "operator-overloading.scs"));

        var point = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Point");
        var addition = point.GetMethod("op_Addition", BindingFlags.Public | BindingFlags.Static);

        Assert.NotNull(addition);
        Assert.True(addition!.IsSpecialName);
        Assert.Equal(2, addition.GetParameters().Length);
        Assert.All(addition.GetParameters(), parameter => Assert.Equal("Point", parameter.ParameterType.Name));
    }

    // An operator name that the naming table does not know keeps its declared name and is not marked special, so
    // it never becomes an operator the runtime cannot call.
    [Fact]
    public void UnknownOperatorName_StaysAPlainStaticMethod()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "operator-unknown-name.scs"));

        var amount = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Amount");
        var plus = amount.GetMethod("plus", BindingFlags.Public | BindingFlags.Static);

        Assert.NotNull(plus);
        Assert.False(plus!.IsSpecialName);
        Assert.Equal(2, plus.GetParameters().Length);
    }
}
