using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class DiscriminatedUnionTests
{
    // Socordia DUs must match the .NET 11 union shape: a sealed struct marked with
    // UnionAttribute, whose cases are nested structs carrying their fields.
    [Fact]
    public void DiscriminatedUnion_IsEmittedAsNet11UnionStruct()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "du.scs"));
        var asm = Assembly.LoadFrom(dll);

        var shape = FindType(asm, "Shape");

        Assert.True(shape.IsValueType);
        Assert.True(shape.IsSealed);
        Assert.Contains(shape.GetCustomAttributesData(),
            a => a.AttributeType.FullName == "System.Runtime.CompilerServices.UnionAttribute");
    }

    [Fact]
    public void DiscriminatedUnion_CaseCarriesItsField()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "du.scs"));
        var asm = Assembly.LoadFrom(dll);

        var circle = FindType(asm, "Shape+Circle");

        Assert.True(circle.IsValueType);
        var field = circle.GetField("radius", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        Assert.Equal(typeof(int), field!.FieldType);
    }

    // Types are prefixed with the per-run root namespace, so match on the suffix.
    private static Type FindType(Assembly asm, string name) =>
        asm.GetTypes().Single(t => t.FullName!.EndsWith("." + name) || t.FullName == name);
}