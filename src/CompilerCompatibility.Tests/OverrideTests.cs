using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `override` replaces a member of the base type, so the runtime calls it through a base reference. The compiled
// method has to be virtual without a slot of its own, which is what the runtime reads as an override.
public class OverrideTests
{
    private static Type Hashed()
    {
        var dll = CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "override.scs"));

        return Assembly.LoadFrom(dll).GetTypes().Single(type => type.Name == "Hashed");
    }

    private static object New(Type hashed, int value) =>
        hashed.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(constructor => constructor.GetParameters().Length > 0)
            .Invoke([value]);

    [Fact]
    public void Override_IsVirtualWithoutANewSlot()
    {
        var hashed = Hashed();

        var getHashCode = hashed.GetMethod("GetHashCode", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.NotNull(getHashCode);
        Assert.True(getHashCode!.IsVirtual);
        Assert.False(getHashCode.IsFinal);

        // The base definition is Object's member, so the slot is the one it declared.
        var baseDefinition = getHashCode.GetBaseDefinition();
        Assert.Equal(typeof(object), baseDefinition.DeclaringType);
        Assert.Equal("GetHashCode", baseDefinition.Name);
    }

    // A call through a base reference is dispatched to the override, which is the whole point of one.
    [Fact]
    public void Override_IsCalledThroughABaseReference()
    {
        var hashed = Hashed();

        var instance = New(hashed, 21);
        var throughBase = (object)instance;

        Assert.Equal(42, throughBase.GetHashCode());
    }

    // A member without `override` keeps a slot of its own, so nothing of the base type is replaced.
    [Fact]
    public void MemberWithoutOverride_IsNotVirtual()
    {
        var hashed = Hashed();

        var plain = hashed.GetMethod("Plain", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        Assert.NotNull(plain);
        Assert.False(plain!.IsVirtual);
    }
}
