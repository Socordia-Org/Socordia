using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `union Shape(Circle, Square);` combines types that already exist, in the shape C# lowers a union declaration to: a
// struct that holds its content as one object reference. It declares no cases of its own, so Circle and Square stay
// the types they are.
public class UnionTests
{
    private static Type FindType(Assembly asm, string name) =>
        asm.GetTypes().Single(t => t.FullName!.EndsWith("." + name) || t.FullName == name);

    private static Type Compile() => FindType(
        Assembly.LoadFrom(CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unions.scs"))),
        "Shape");

    [Fact]
    public void Union_IsAnUnionStruct()
    {
        var shape = Compile();

        Assert.True(shape.IsValueType);
        Assert.True(shape.IsSealed);
        Assert.Contains(shape.GetCustomAttributesData(),
            a => a.AttributeType.FullName == "System.Runtime.CompilerServices.UnionAttribute");
    }

    // One constructor per case type; the case types are the types the declaration names, not generated subtypes.
    [Fact]
    public void Union_HasAConstructorPerCaseType()
    {
        var shape = Compile();

        var constructors = shape
            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(ctor => ctor.GetParameters().Single().ParameterType.Name)
            .OrderBy(name => name, StringComparer.Ordinal);

        Assert.Equal(["Circle", "Square"], constructors);
    }

    // The content is reachable through `Value`, the getter the union pattern expects.
    [Fact]
    public void Union_ExposesTheValueThroughAGetter()
    {
        var getter = Compile().GetMethod("get_Value", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.NotNull(getter);
        Assert.Equal(typeof(object), getter!.ReturnType);
    }

    // The case types keep their own members: the union adds no subtypes below them.
    [Fact]
    public void CaseTypes_AreTheNamedTypes()
    {
        var asm = Assembly.LoadFrom(
            CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "unions.scs")));

        Assert.NotNull(FindType(asm, "Circle").GetField("radius", BindingFlags.Public | BindingFlags.Instance));
        Assert.NotNull(FindType(asm, "Square").GetField("side", BindingFlags.Public | BindingFlags.Instance));
        Assert.DoesNotContain(asm.GetTypes(), t => t.Name is "Circle" or "Square" && t.DeclaringType is not null);
    }

    [Fact]
    public void Content_DecidesTextAndHashCode()
    {
        var shape = Compile();

        Assert.NotNull(shape.GetMethod("ToString", BindingFlags.Public | BindingFlags.Instance));
        Assert.NotNull(shape.GetMethod("GetHashCode", BindingFlags.Public | BindingFlags.Instance));
    }
}