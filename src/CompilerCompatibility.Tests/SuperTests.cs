using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `super.Member` reaches the base class like C#'s `base.Member`: calls are direct to the base member and therefore
// bypass the override of the current class.
public class SuperTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "super.scs"))));

    private static Type Globals() => Compiled.Value.GetTypes().Single(type => type.Name == "Globals");

    private static T Call<T>(string name) =>
        (T)Globals().GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;

    [Fact]
    public void SuperMethod_BypassesTheOverride()
    {
        Assert.Equal("loud(base:21)", Call<string>("describeLoud"));
    }

    [Fact]
    public void SuperMember_ReadsBaseFieldAndProperty()
    {
        Assert.Equal("base:5:5:10", Call<string>("readBaseMembers"));
    }

    [Fact]
    public void SuperField_CanBeWritten()
    {
        Assert.Equal(7, Call<int>("writeBaseField"));
    }

    [Fact]
    public void SuperProperty_WritesThroughTheBaseSetter()
    {
        Assert.Equal(5, Call<int>("writeBaseProperty"));
    }

    [Fact]
    public void SuperOnGenericBase_ResolvesTheSubstitutedMember()
    {
        Assert.Equal("hi!", Call<string>("emphasizedText"));
    }

    [Fact]
    public void SuperOnGenericDerivedClass_UsesTheSubstitutedBaseType()
    {
        Assert.Equal("ok", Call<string>("genericDerivedText"));
    }

    // A class without an explicit base inherits System.Object, so its members are reachable through `super`.
    [Fact]
    public void Super_CanCallAnInheritedObjectMember()
    {
        var counterType = Compiled.Value.GetTypes().Single(type => type.Name == "LoudCounter");
        var counter = Activator.CreateInstance(counterType, 1)!;

        var baseHashOf = Globals().GetMethod("baseHashOf", BindingFlags.Public | BindingFlags.Static)!;
        Assert.Equal(counter.GetHashCode(), (int)baseHashOf.Invoke(null, [counter])!);
    }

    [Fact]
    public void Super_InStaticMember_IsAnError()
    {
        var source = Path.Combine(Path.GetTempPath(), $"super_static_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            public class Derived
            {
                static func Hash() -> i32
                {
                    return super.GetHashCode();
                }
            }

            func main() { }
            """);

        try
        {
            var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));
            Assert.Contains("instance member", error.Message);
        }
        finally
        {
            File.Delete(source);
        }
    }
}
