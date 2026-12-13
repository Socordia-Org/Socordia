using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A struct is a real value type: it derives from System.ValueType, its default is the zeroed value, and a member that
// writes a field changes the value it was called on.
public class StructValueTypeTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "struct-value-type.scs"))));

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static int Call(string name) => (int)Named("Globals")
        .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
        .Invoke(null, null)!;

    // The type is emitted as a value type, so the runtime treats it as one.
    [Fact]
    public void Struct_IsAValueType()
    {
        var point = Named("Point");

        Assert.True(point.IsValueType);
        Assert.Equal(typeof(ValueType), point.BaseType);
    }

    // A declared constructor and the generated parameterless one both build the value.
    [Fact]
    public void StructWithDeclaredConstructor_IsConstructible()
    {
        Assert.Equal(5, Call("declaredCtor"));
        Assert.Equal(0, Call("declaredCtorDefault"));
    }

    // `default` of a struct is the zeroed value and not a missing reference.
    [Fact]
    public void Default_IsTheZeroedValue()
    {
        Assert.Equal(0, Call("defaultFields"));
    }

    // A member call reaches the value on a local and on a parameter alike.
    [Fact]
    public void Member_IsCalledOnALocalAndOnAParameter()
    {
        Assert.Equal(7, Call("memberOnLocal"));
        Assert.Equal(7, Call("memberOnParameter"));
    }

    // A member that writes a field changes the value, which is what separates a value type from an object.
    [Fact]
    public void MutatingMember_ChangesTheValue()
    {
        Assert.Equal(42, Call("bumpingMember"));
    }

    // A field write goes through a pointer to the value, on a local and on a by-value parameter alike. Before, the
    // write crashed in the IR with "obj == null || obj.ResultType.IsPointerOrObject()".
    [Fact]
    public void FieldWrite_ReachesTheValue()
    {
        Assert.Equal(9, Call("fieldWriteOnLocal"));
        Assert.Equal(40, Call("fieldWriteOnParameter"));
    }

    // A property is read and written through an accessor that takes the pointer as well.
    [Fact]
    public void Property_IsReadOnALocalAndOnAParameter()
    {
        Assert.Equal(6, Call("propertyOnLocal"));
        Assert.Equal(10, Call("propertyOnParameter"));
    }

    [Fact]
    public void PropertySetter_WritesTheValue()
    {
        Assert.Equal(40, Call("propertySetterOnParameter"));
    }

    // A value that has no storage is copied into a local, so the accessor still gets a pointer.
    [Fact]
    public void Property_OfATemporary_IsRead()
    {
        Assert.Equal(0, Call("propertyOfTemporary"));
    }
}