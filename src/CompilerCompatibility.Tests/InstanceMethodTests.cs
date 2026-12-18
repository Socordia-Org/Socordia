using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

public class InstanceMethodTests
{
    private static (Type Globals, Type Declared, object Instance) Compile()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "instance-methods.scs"));
        var assembly = Assembly.LoadFrom(dll);

        var point = assembly.GetTypes().Single(type => type.Name == "Point");

        return (CompilerRunner.ProgramGlobals(assembly),
            point,
            point.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Single(ctor => ctor.GetParameters().Length == 2).Invoke([1, 2]));
    }

    // `p.Doubled()` calls the method on the receiver, and the method reads the fields of that receiver.
    [Fact]
    public void MemberCall_ReturnsAValueAndReadsTheReceiverFields()
    {
        var (globals, _, instance) = Compile();

        var doubled = globals.GetMethod("doubled", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal(2, doubled.Invoke(null, [instance]));
    }

    // A member call used as a statement is emitted too, and the receiver it changes stays changed.
    [Fact]
    public void MemberCall_AsAStatement_WritesTheReceiverField()
    {
        var (globals, point, instance) = Compile();

        var shift = globals.GetMethod("shift", BindingFlags.Public | BindingFlags.Static)!;
        shift.Invoke(null, [instance, 5]);

        Assert.Equal(6, point.GetField("X")!.GetValue(instance));
    }
}
