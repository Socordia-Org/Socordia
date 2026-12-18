using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class FieldAccessTests
{
    private static (Type Globals, Type Declared) Compile(string fixture, string declaredType)
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", fixture));
        var assembly = Assembly.LoadFrom(dll);

        return (CompilerRunner.ProgramGlobals(assembly),
            assembly.GetTypes().Single(type => type.Name == declaredType));
    }

    // A `let` in a type body is a field of that type, not a global variable.
    [Fact]
    public void TypeBodyVariable_IsAFieldOfTheType()
    {
        var (globals, point) = Compile("fields.scs", "Point");

        var fields = point.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.Equal(["X", "Y"], fields.Select(field => field.Name));
        Assert.All(fields, field => Assert.Equal("Int32", field.FieldType.Name));
        Assert.Empty(globals.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly));
    }

    // The constructor assigns the fields by name, so the instance carries the values it was built with.
    [Fact]
    public void Constructor_AssignsFields()
    {
        var (globals, point) = Compile("fields.scs", "Point");

        var constructor = point.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .Single(ctor => ctor.GetParameters().Length == 2);
        var instance = constructor.Invoke([1, 2]);

        var sum = globals.GetMethod("sum", BindingFlags.Public | BindingFlags.Static)!;
        Assert.Equal(3, sum.Invoke(null, [instance]));
    }

    // `p.X = p.X + 1` reads the field of the instance and stores the new value back into it.
    [Fact]
    public void MemberAccess_ReadsAndWritesTheField()
    {
        var (globals, point) = Compile("fields.scs", "Point");

        var instance = point.GetConstructors().Single(ctor => ctor.GetParameters().Length == 2).Invoke([1, 2]);
        var bump = globals.GetMethod("bump", BindingFlags.Public | BindingFlags.Static)!;

        bump.Invoke(null, [instance]);

        Assert.Equal(2, point.GetField("X")!.GetValue(instance));
    }

    // Without a declared constructor the generated one takes every field in order, so `Vec::new(5, 8)` works. A struct
    // has the parameterless constructor besides it, so `Vec::new()` works as well.
    [Fact]
    public void StructWithoutConstructor_GetsTheGeneratedOne()
    {
        var (globals, vec) = Compile("auto-constructor.scs", "Vec");

        Assert.Contains(vec.GetConstructors(), candidate => candidate.GetParameters().Length == 0);

        var constructor = vec.GetConstructors().Single(candidate => candidate.GetParameters().Length == 2);
        Assert.Equal(["X", "Y"], constructor.GetParameters().Select(parameter => parameter.Name));

        var instance = constructor.Invoke([5, 8]);
        var sum = globals.GetMethod("sum", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal(13, sum.Invoke(null, [instance]));
    }
}
