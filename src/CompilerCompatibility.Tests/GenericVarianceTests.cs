using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Declaration-site variance on generic interfaces: the flags reach the emitted metadata and a conversion between two
// constructions of the same interface respects the declared direction.
public class GenericVarianceTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "generic-variance.scs"),
            null, null, "GenericVarianceTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

    [Fact]
    public void VarianceFlags_AreEmittedOnTheGenericParameters()
    {
        var producer = Named("IProducer`1").GetGenericArguments().Single();
        var consumer = Named("IConsumer`1").GetGenericArguments().Single();

        Assert.True(producer.GenericParameterAttributes.HasFlag(GenericParameterAttributes.Covariant));
        Assert.False(producer.GenericParameterAttributes.HasFlag(GenericParameterAttributes.Contravariant));
        Assert.True(consumer.GenericParameterAttributes.HasFlag(GenericParameterAttributes.Contravariant));
        Assert.False(consumer.GenericParameterAttributes.HasFlag(GenericParameterAttributes.Covariant));
    }

    [Fact]
    public void CovariantInterface_ConvertsToTheBaseTypeArgument()
    {
        Assert.Equal(true, Call("covariantAssignment"));
    }

    [Fact]
    public void ContravariantInterface_ConvertsToTheDerivedTypeArgument()
    {
        Assert.Equal("consumed", Call("contravariantAssignment"));
    }

    [Fact]
    public void ImportedCovariantInterface_ConvertsToTheBaseTypeArgument()
    {
        Assert.Equal(true, Call("covariantBclAssignment"));
    }

    [Theory]
    [InlineData("variance-covariant-input.scs", "covariant and is used in an input position")]
    [InlineData("variance-contravariant-output.scs", "contravariant and is used in an output position")]
    [InlineData("variance-class.scs", "only allowed on interface type parameters")]
    [InlineData("variance-mixin.scs", "only allowed on interface type parameters")]
    [InlineData("variance-invariant-nested.scs", "used inside an invariant type")]
    public void InvalidVariance_IsReported(string fixture, string expected)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", fixture);
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(path));

        Assert.Contains(expected, ex.Message, StringComparison.Ordinal);
    }
}
