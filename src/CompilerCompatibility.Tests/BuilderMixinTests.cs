using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `Builder` adds one mutable fluent `With<Field>` per field and a `Build` method to a type.
public class BuilderMixinTests
{
    private static readonly Lazy<Assembly> Loaded = new(() => Assembly.LoadFrom(CompilerRunner.CompileWith([
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Mixins", "builder.scs"),
        .. CompilerRunner.BaseMixinSources
    ])));

    private static object New(Type type, params object[] arguments) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == arguments.Length)
            .Invoke(arguments);

    private static FieldInfo Field(Type type, string name) =>
        type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!;

    [Fact]
    public void Builder_WithMethodsMutateTheSameInstanceAndBuildReturnsIt()
    {
        var personType = Loaded.Value.GetTypes().Single(type => type.Name == "Person");
        var person = New(personType, "old", 0);

        var withName = personType.GetMethod("WithName")!;
        var withAge = personType.GetMethod("WithAge")!;
        var build = personType.GetMethod("Build")!;

        var afterName = withName.Invoke(person, ["Ada"])!;
        Assert.Same(person, afterName);
        Assert.Equal("Ada", Field(personType, "Name").GetValue(person));

        var afterAge = withAge.Invoke(afterName, [36])!;
        Assert.Same(person, afterAge);
        Assert.Equal(36, Field(personType, "Age").GetValue(person));

        var built = build.Invoke(afterAge, null)!;
        Assert.Same(person, built);
    }

    [Fact]
    public void Builder_WorksWithChainedCallsInSource()
    {
        var globals = CompilerRunner.ProgramGlobals(Loaded.Value);
        var person = globals.GetMethod("chainedPerson")!.Invoke(null, null)!;
        var personType = person.GetType();

        Assert.Equal("Ada", Field(personType, "Name").GetValue(person));
        Assert.Equal(36, Field(personType, "Age").GetValue(person));

        var point = globals.GetMethod("chainedPoint")!.Invoke(null, null)!;
        var pointType = point.GetType();

        Assert.Equal(4, Field(pointType, "X").GetValue(point));
        Assert.Equal(5, Field(pointType, "Y").GetValue(point));
    }
}
