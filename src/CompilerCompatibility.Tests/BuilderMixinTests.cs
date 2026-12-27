using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `Builder` adds a nested `<Type>Builder` with one `With<Field>` per field and a `Build` method that returns a new value.
public class BuilderMixinTests
{
    private static readonly Lazy<Assembly> Loaded = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith([
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "builder.scs"),
        .. CompilerRunner.BaseMixinSources
    ])));

    private static FieldInfo Field(Type type, string name) =>
        type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!;

    [Fact]
    public void Builder_SettersReturnTheBuilderAndBuildReturnsANewValue()
    {
        var personType = Loaded.Value.GetTypes().Single(type => type.Name == "Person");
        var builderType = personType.GetNestedType("Builder")!;
        var builder = builderType.GetConstructor(Type.EmptyTypes)!.Invoke(null);

        var withName = builderType.GetMethod("WithName")!;
        var withAge = builderType.GetMethod("WithAge")!;
        var build = builderType.GetMethod("Build")!;

        var afterName = withName.Invoke(builder, ["Ada"])!;
        Assert.Same(builder, afterName);

        var afterAge = withAge.Invoke(afterName, [36])!;
        Assert.Same(builder, afterAge);

        var built = build.Invoke(afterAge, null)!;
        Assert.IsType(personType, built);
        Assert.Equal("Ada", Field(personType, "Name").GetValue(built));
        Assert.Equal(36, Field(personType, "Age").GetValue(built));
    }

    [Fact]
    public void Builder_WorksWithChainedCallsInSource()
    {
        var globals = CompilerRunner.ProgramGlobals(Loaded.Value);
        var person = globals.GetMethod("chainedPerson")!.Invoke(null, null)!;
        var personType = person.GetType();

        Assert.Equal("Ada", Field(personType, "Name").GetValue(person));
        Assert.Equal(36, Field(personType, "Age").GetValue(person));
    }
}
