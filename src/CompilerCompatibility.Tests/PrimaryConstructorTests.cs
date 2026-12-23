using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A primary constructor is written after the type's name, like C#'s. The compiler generates the `.ctor` that stores
// the arguments and a read-only property per parameter; a `mut` parameter's property is writable.
public class PrimaryConstructorTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "primary-constructor.scs"))));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static MethodInfo Method(string name) =>
        Named("Globals").GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;

    private static object? Call(string name, params object[] arguments) => Method(name).Invoke(null, arguments);

    // The arguments reach the type through the generated constructor, in the order they are written.
    [Fact]
    public void Constructor_TakesThePrimaryParameters()
    {
        var ctor = Named("Person").GetConstructors().Single(constructor => constructor.GetParameters().Length > 0);

        Assert.Equal<string>(["String", "Int32"],
            [.. ctor.GetParameters().Select(parameter => parameter.ParameterType.Name)]);
    }

    // Each parameter is readable as a property named like it, and there is no setter because nothing said `mut`.
    [Fact]
    public void Parameter_BecomesAReadOnlyProperty()
    {
        Assert.NotNull(Named("Person").GetMethod("get_name"));
        Assert.NotNull(Named("Person").GetMethod("get_age"));
        Assert.Null(Named("Person").GetMethod("set_name"));
    }

    [Fact]
    public void MutParameter_BecomesAWritableProperty()
    {
        var counter = Call("buildCounter");

        Assert.Equal(5, Call("countOf", counter!));

        Call("bump", counter!);

        Assert.Equal(6, Call("countOf", counter!));
    }

    [Fact]
    public void ConstructedValue_KeepsItsArguments()
    {
        var person = Call("buildPerson");

        Assert.Equal(36, Call("ageOf", person!));
        Assert.Equal("Ada", Call("nameOf", person!));
    }

    // A struct takes a primary constructor too and keeps its parameterless one.
    [Fact]
    public void Struct_PrimaryConstructorBuildsTheValue()
    {
        var point = Call("buildPoint");

        Assert.Equal(7, Call("sumOf", point!));
        Assert.Contains(Named("Point").GetConstructors(), ctor => ctor.GetParameters().Length == 0);
    }

    // A type written without braces gets an empty constructor, so it can be built.
    [Fact]
    public void BodilessClass_CanBeBuilt()
    {
        Assert.NotNull(Call("newMarker"));
        Assert.Contains(Named("Marker").GetConstructors(), ctor => ctor.GetParameters().Length == 0);
    }

    // A mixin `$init` constructor takes the primary parameters itself, so the primary constructor does not add a second
    // one with the same signature. The backing-field store is emitted into the mixin-generated constructor.
    [Fact]
    public void MixinInit_ReplacesTheGeneratedPrimaryConstructor()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features",
            "init-defaults.scs"));
        var assembly = Assembly.LoadFrom(dll);
        var config = assembly.GetTypes().Single(type => type.Name == "Config");
        var globals = CompilerRunner.ProgramGlobals(assembly);
        var constructors = config.GetConstructors()
            .Where(constructor => constructor.GetParameters().Length == 1
                                  && constructor.GetParameters()[0].ParameterType == typeof(int))
            .ToList();

        Assert.Single(constructors);

        var created = globals.GetMethod("makeConfig", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static)!.Invoke(null, [7]);

        Assert.Equal(7, (int)globals.GetMethod("portOf", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static)!.Invoke(null, [created])!);
        Assert.Equal("localhost", globals.GetMethod("hostOf", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static)!.Invoke(null, [created]));

        globals.GetMethod("setPort", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static)!.Invoke(null, [created, 9]);
        Assert.Equal(9, (int)globals.GetMethod("portOf", BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static)!.Invoke(null, [created])!);
    }

    // A parameter that names a field cannot store into it, because inside the constructor the parameter hides the
    // field. That is reported instead of emitting a store into the argument.
    [Fact]
    public void ParameterThatNamesAField_IsAnError()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors",
            "primary-constructor-clash.scs");

        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("clashes with a field", ex.Message);
    }
}
