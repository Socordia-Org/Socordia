using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Generic types of the runtime are instantiated on use: the definition is looked up by arity and the
// type arguments are substituted in the constructors, members, fields and signatures.
public class GenericTypeTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "generic-types.scs"),
            null, null, "GenericTypeTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void GenericList_ConstructsAndCallsItsMembers()
    {
        Assert.Equal(42, Call("sumViaIndex"));
        Assert.Equal("hello", Call("firstText"));
        Assert.Equal(1, Call("count"));
    }

    [Fact]
    public void FullyQualifiedGenericType_IsResolvedWithoutImport()
    {
        var list = Assert.IsType<List<string>>(Call("qualified"));
        Assert.Equal("qualified", Assert.Single(list));
    }

    [Fact]
    public void GenericDictionary_UsesItsIndexer()
    {
        Assert.Equal(42, Call("dictPutGet"));
    }

    [Fact]
    public void GenericStruct_FieldsCarryTheSubstitutedTypes()
    {
        Assert.Equal("k", Call("pairKey"));
        Assert.Equal(7, Call("pairValueThroughParameter"));
    }

    [Fact]
    public void GenericList_IsAssignableToItsGenericInterface()
    {
        var items = Assert.IsAssignableFrom<IEnumerable<string>>(Call("toInterface"));
        Assert.Equal("via-interface", Assert.Single(items));
    }

    [Fact]
    public void GenericType_WorksInParametersDefaultTypeOfAndCast()
    {
        Assert.Null(Call("defaultList"));
        Assert.Equal(typeof(List<string>), Call("typeOfList"));
        Assert.Equal(2, Call("countThroughParameter"));

        var globals = Compiled.Value.GetTypes().Single(type => type.Name == "Globals");
        var cast = globals.GetMethod("castFromObject", BindingFlags.Public | BindingFlags.Static)!;
        var list = new List<string> { "cast" };
        Assert.Same(list, cast.Invoke(null, [list]));
    }

    [Fact]
    public void NestedGenericTypes_AreInstantiatedInTheirMembers()
    {
        Assert.Equal(5, Call("nestedGeneric"));
    }

    [Fact]
    public void ArrayOfGenericType_IsCreatedAndIndexed()
    {
        Assert.Equal(1, Call("listArray"));
    }

    [Fact]
    public void GenericType_IsUsableAsFieldTypeOfADeclaredClass()
    {
        Assert.Equal(2, Call("bagCount"));
    }

    [Fact]
    public void GenericInterface_IsImplementedAndDispatchesThroughTheInterface()
    {
        var point = Compiled.Value.GetTypes().Single(type => type.Name == "Point");
        var contract = typeof(IEquatable<>).MakeGenericType(point);

        Assert.Contains(contract, point.GetInterfaces());
        Assert.Equal(true, Call("pointsEqual"));
        Assert.Equal(false, Call("pointsDifferent"));
    }
}
