using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A field whose name starts with `__` is internal state, so the generated field constructor leaves it out.
public class InternalFieldTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "internal-fields.scs"),
            null, null, "InternalFieldTestOut")));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static string[] ConstructorParameters(string type) =>
        [.. Named(type).GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(ctor => string.Join(",", ctor.GetParameters().Select(parameter => parameter.Name)))
            .OrderBy(text => text, StringComparer.Ordinal)];

    [Fact]
    public void FieldConstructor_LeavesOutAnInternalField()
    {
        Assert.Equal(["", "Key"], ConstructorParameters("Cache"));
    }

    [Fact]
    public void InternalField_IsStillAFieldOfTheType()
    {
        var field = Named("Cache").GetField("__hits", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.NotNull(field);

        var instance = Activator.CreateInstance(Named("Cache"), 7)!;

        Assert.Equal(0, field.GetValue(instance));
    }

    // A type with only internal fields is built by the parameterless constructor, which the field constructor would equal.
    [Fact]
    public void TypeWithOnlyInternalFields_HasNoFieldConstructor()
    {
        Assert.Equal([""], ConstructorParameters("OnlyInternal"));
    }

    // The derived class repeats the fields of its base class that are not internal, and its own.
    [Fact]
    public void DerivedClass_DoesNotRepeatTheInternalFieldOfItsBase()
    {
        Assert.Equal(["", "Id,Name"], ConstructorParameters("Derived"));
    }

    [Fact]
    public void Struct_LeavesOutAnInternalField()
    {
        Assert.Equal(["", "Value"], ConstructorParameters("Reading"));
    }
}
