using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `x.Member += value` on a member of a struct type calls the type's `add_assign` overload and stores its result back
// into the member, instead of rewriting the statement into `x.Member = x.Member + value`.
public class CompoundOperatorTests
{
    private static (Type Wallet, Type Money, Type Globals) Compile()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "compound_overload.scs"));
        var assembly = Assembly.LoadFrom(dll);

        return (assembly.GetTypes().Single(type => type.Name == "Wallet"),
            assembly.GetTypes().Single(type => type.Name == "Money"),
            assembly.GetTypes().Single(type => type.Name == "Globals"));
    }

    // The overload adds one more than the plain sum, so a balance of 10 credited with 5 reads 16 and not 15.
    [Fact]
    public void CompoundAssignment_CallsTheCompoundOverloadAndStoresItsResult()
    {
        var (wallet, money, globals) = Compile();
        var balance = Activator.CreateInstance(money, 10)!;
        var instance = Activator.CreateInstance(wallet, balance)!;
        var amount = Activator.CreateInstance(money, 5)!;

        globals.GetMethod("credit", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [instance, amount]);
        var read = globals.GetMethod("readBalance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [instance]);

        Assert.Equal(16, read);
    }

    // `*=` and `/=` call their own overloads: 5 * 5 + 2 is 27, and 5 / 5 + 3 is 4, neither of which is the plain product or
    // quotient.
    [Theory]
    [InlineData("multiplyLocal", 27)]
    [InlineData("divideLocal", 4)]
    public void LocalCompoundAssignment_OfMultiplyAndDivide_CallsItsOverload(string function, int expected)
    {
        var (_, money, globals) = Compile();
        var amount = Activator.CreateInstance(money, 5)!;

        var read = globals.GetMethod(function, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [amount]);

        Assert.Equal(expected, read);
    }

    // A local of a type with a compound overload uses it too. `creditLocal` copies 5 into `total` and adds 5, so the
    // overload gives 5 + 5 + 1 = 11, and the plain sum would give 10.
    [Fact]
    public void LocalCompoundAssignment_CallsTheCompoundOverload()
    {
        var (_, money, globals) = Compile();
        var amount = Activator.CreateInstance(money, 5)!;

        var read = globals.GetMethod("creditLocal", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [amount]);

        Assert.Equal(11, read);
    }
}
