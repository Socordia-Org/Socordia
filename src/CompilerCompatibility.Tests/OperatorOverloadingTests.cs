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
    public void UnknownOperatorName_IsAnError()
    {
        // SOC033: a name the language does not overload is an error, so no operator can be emitted under it.
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "Errors", "operator-unknown-name.scs")));

        Assert.Contains("SOC033", ex.Message, StringComparison.Ordinal);
        Assert.Contains("'plus' is not an operator name", ex.Message, StringComparison.Ordinal);
    }

    // The operator is reachable from source: `a + b` on two values of the declaring type calls the emitted method.
    [Fact]
    public void Addition_CallsTheOperatorOfTheDeclaringType()
    {
        var globals = GlobalsOf("operator-call.scs");

        Assert.Equal(3, globals.GetMethod("total")!.Invoke(null, null));
    }

    // `==` and `!=` are two declarations, as in C#: each one is called through its own operator.
    [Fact]
    public void Equality_CallsTheOperatorOfTheDeclaringType()
    {
        var globals = GlobalsOf("operator-call.scs");

        Assert.Equal(true, globals.GetMethod("same")!.Invoke(null, null));
        Assert.Equal(true, globals.GetMethod("different")!.Invoke(null, null));
    }

    // `9 % duration` has an i32 on the left, so the operator is looked up on the right operand's type.
    [Fact]
    public void Modulo_WithUserTypeOnTheRight_CallsTheOperatorOfThatType()
    {
        var globals = GlobalsOf("modulo-operator.scs");

        Assert.Equal(1, globals.GetMethod("remainderOfDuration")!.Invoke(null, null));
    }

    // Two integers keep the built-in remainder, even when a user type declares `mod`.
    [Fact]
    public void Modulo_OfTwoIntegers_KeepsTheBuiltInRemainder()
    {
        var globals = GlobalsOf("modulo-operator.scs");

        Assert.Equal(1, globals.GetMethod("builtinRemainder")!.Invoke(null, null));
    }

    // A bare `none` calls the `none` operator of the type it is expected to be, at a declaration, an assignment and an
    // argument. The operator returns a value without a flag set, so the result of each is false.
    [Theory]
    [InlineData("declaredNone")]
    [InlineData("assignedNone")]
    [InlineData("argumentNone")]
    [InlineData("genericNone")]
    public void None_CallsTheNoneOperatorOfTheExpectedType(string function)
    {
        var globals = GlobalsOf("none-operator.scs");

        Assert.Equal(false, globals.GetMethod(function)!.Invoke(null, null));
    }

    // A `none` operator takes no operands: one with an operand is reported at the declaration.
    [Fact]
    public void NoneOperatorWithOperand_IsReported()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "Errors", "none-operator-operand.scs")));

        Assert.Contains("The 'none' operator takes no operands", ex.Message, StringComparison.Ordinal);
    }

    // A `none` operator returns the type of its implement block, so one that returns another type is reported.
    [Fact]
    public void NoneOperatorWithWrongReturn_IsReported()
    {
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "Errors", "none-operator-return.scs")));

        Assert.Contains("must return 'WrongReturn'", ex.Message, StringComparison.Ordinal);
    }

    // A field with an initializer is written into the constructor, so a new value starts with the initialized field.
    [Fact]
    public void InstanceFieldInitializer_IsWrittenIntoTheConstructor()
    {
        var globals = GlobalsOf("instance-field-initializer.scs");

        Assert.Equal(5, globals.GetMethod("plainCount")!.Invoke(null, null));
    }

    // A type without a `none` operator takes the `default` operator for a bare `none`, so its value is the default one.
    [Fact]
    public void None_WithoutNoneOperator_FallsBackToTheDefaultOperator()
    {
        var globals = GlobalsOf("none-operator.scs");

        Assert.Equal(true, globals.GetMethod("fromNoneFallsBackToDefault")!.Invoke(null, null));
    }

    private static Type GlobalsOf(string fixture) =>
        Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
                fixture)))
            .GetTypes().Single(type => type.Name == "Globals");

    // A declaration with the wrong number of operands is not an operator for `+`: the compiler says so instead of
    // reading past the signature of the method (it used to fail with "Index was outside the bounds of the array").
    [Fact]
    public void OperatorWithTheWrongNumberOfOperands_IsReported()
    {
        var source = Path.Combine(Path.GetTempPath(), $"op_arity_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            class Box includes Constructor
            {
                let Value: i32;
            }

            implement Box
            {
                operator func add(other: Box) -> Box
                {
                    return other;
                }
            }

            func total() -> i32
            {
                let c = Box::new(1) + Box::new(2);
                return c.Value;
            }
            """);

        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("No operator '+' for 'Box' and 'Box'", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("outside the bounds", error.Message, StringComparison.Ordinal);
    }

    // A user type on the right of `%` without a `mod` operator is reported as a missing operator, not as a crash.
    [Fact]
    public void Modulo_WithoutModOperator_IsAnError()
    {
        var source = Source("""
            class Box {
                let Value: i32;
                constructor(value: i32) { self.Value = value; }
            }

            func remainder() -> i32 {
                let r = 9 % Box::new(2);
                return 0;
            }
            """);

        var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([source]));

        Assert.Contains("No operator '%' for 'Int32' and 'Box'", error.Message, StringComparison.Ordinal);
    }

    // The `mod` operator is emitted under the CIL name `op_Modulus`, so C# consumers can call it as well.
    [Fact]
    public void ModOperator_IsEmittedAsOpModulus()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "modulo-operator.scs"));

        var duration = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Duration");
        var modulus = duration.GetMethod("op_Modulus", BindingFlags.Public | BindingFlags.Static);

        Assert.NotNull(modulus);
        Assert.True(modulus!.IsSpecialName);
    }

    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"mod_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);

        return path;
    }
}

