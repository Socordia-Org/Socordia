using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// The standard mixins of the base library generate real members: `Equals`, the equality operators, `CompareTo` and
// `GetHashCode`, all built from the fields of the type they are included in.
public class StandardMixinTests
{
    private static readonly BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static (Type Globals, Type Point) Compile()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs");
        var dll = CompilerRunner.CompileWith([source, .. CompilerRunner.BaseMixinSources]);
        var assembly = Assembly.LoadFrom(dll);

        return (assembly.GetTypes().Single(type => type.Name == "Globals"),
            assembly.GetTypes().Single(type => type.Name == "Point"));
    }

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single()
            .Invoke(arguments);

    private static MethodInfo Method(Type type, string name) =>
        type.GetMethods(Declared).First(method => method.Name == name && method.GetParameters().Length == 1);

    [Fact]
    public void Equality_ComparesTheFields()
    {
        var (_, point) = Compile();
        var equals = Method(point, "Equals");
        var operatorEquality = point.GetMethod("op_Equality", BindingFlags.Public | BindingFlags.Static)!;
        var operatorInequality = point.GetMethod("op_Inequality", BindingFlags.Public | BindingFlags.Static)!;

        var point12 = New(point, 1, 2);
        var samePoint = New(point, 1, 2);
        var otherPoint = New(point, 3, 4);

        Assert.Equal(true, equals.Invoke(point12, [samePoint]));
        Assert.Equal(false, equals.Invoke(point12, [otherPoint]));

        Assert.Equal(true, operatorEquality.Invoke(null, [point12, samePoint]));
        Assert.Equal(false, operatorEquality.Invoke(null, [point12, otherPoint]));

        Assert.Equal(true, operatorInequality.Invoke(null, [point12, otherPoint]));
        Assert.Equal(false, operatorInequality.Invoke(null, [point12, samePoint]));
    }

    [Fact]
    public void CompareTo_OrdersByTheFirstFieldThatDiffers()
    {
        var (_, point) = Compile();
        var compareTo = Method(point, "CompareTo");

        var point12 = New(point, 1, 2);
        var samePoint = New(point, 1, 2);
        var otherPoint = New(point, 3, 4);

        Assert.Equal(0, compareTo.Invoke(point12, [samePoint]));
        Assert.Equal(-1, compareTo.Invoke(point12, [otherPoint]));
        Assert.Equal(1, compareTo.Invoke(otherPoint, [point12]));
    }

    // The hash mixes the fields, so a different field value gives a different hash for the sample values used here.
    [Fact]
    public void GetHashCode_UsesTheFields()
    {
        var (_, point) = Compile();
        var getHashCode = point.GetMethod("GetHashCode", Declared, Type.EmptyTypes)!;

        var point12 = New(point, 1, 2);
        var samePoint = New(point, 1, 2);
        var otherPoint = New(point, 3, 4);

        Assert.Equal(getHashCode.Invoke(point12, null), getHashCode.Invoke(samePoint, null));
        Assert.NotEqual(getHashCode.Invoke(point12, null), getHashCode.Invoke(otherPoint, null));
    }

    // `Copy` builds a new instance from every field, including a field that a later mixin of the clause declares.
    [Fact]
    public void Copy_CreatesANewInstanceWithTheFieldsOfTheMixins()
    {
        var dll = CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs"),
            .. CompilerRunner.BaseMixinSources
        ]);
        var entry = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Entry");

        var constructor = entry.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single();
        var original = constructor.Invoke([5, 7]);

        var copy = entry.GetMethod("Copy", Declared, Type.EmptyTypes)!.Invoke(original, null);

        Assert.NotSame(original, copy);

        foreach (var field in entry.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            Assert.Equal(field.GetValue(original), field.GetValue(copy));
        }
    }

    // The mixins are available for a struct as well, and they are generated into its members the same way.
    [Fact]
    public void Struct_CanIncludeTheStandardMixins()
    {
        var dll = CompilerRunner.CompileWith([
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "standard-mixins.scs"),
            .. CompilerRunner.BaseMixinSources
        ]);
        var vec = Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Vec");

        Assert.Contains("Equals", vec.GetMethods(Declared).Select(method => method.Name));
        Assert.Contains("CompareTo", vec.GetMethods(Declared).Select(method => method.Name));
        Assert.Contains("GetHashCode", vec.GetMethods(Declared).Select(method => method.Name));
    }
}
