using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `self` is the current instance inside an instance member, like C#'s `this`.
public class SelfTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "self.scs"))));

    private static Type Globals() => Compiled.Value.GetTypes().Single(type => type.Name == "Globals");

    private static T Call<T>(string name) =>
        (T)Globals().GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;

    [Fact]
    public void SelfField_IsWrittenInTheConstructor()
    {
        Assert.Equal(5, Call<int>("createdAccount"));
    }

    [Fact]
    public void SelfField_ReachesPastAHiddenParameter()
    {
        Assert.Equal(9, Call<int>("shadowedParameter"));
    }

    [Fact]
    public void SelfMethod_CallsAMemberOfTheInstance()
    {
        Assert.Equal(11, Call<int>("selfMethodCall"));
    }

    [Fact]
    public void Self_CanBeReturnedAsTheInstance()
    {
        Assert.Equal(12, Call<int>("selfAsValue"));
    }

    [Fact]
    public void SelfProperty_WritesThroughTheAccessor()
    {
        Assert.Equal(10, Call<int>("selfPropertyWrite"));
    }

    [Fact]
    public void SelfInGenericClass_UsesTheSubstitutedType()
    {
        Assert.Equal("ok", Call<string>("genericSelf"));
    }

    [Fact]
    public void SelfInStruct_MutatesTheReceiver()
    {
        Assert.Equal(33, Call<int>("structSelf"));
    }

    [Fact]
    public void Self_InStaticMember_IsAnError()
    {
        AssertCompileError("""
            public class Broken
            {
                static func Value() -> i32
                {
                    return self.Value;
                }
            }

            func main() { }
            """, "instance member");
    }

    [Fact]
    public void Self_CannotBeAssigned()
    {
        AssertCompileError("""
            public class Broken
            {
                func Reset()
                {
                    self = self;
                }
            }

            func main() { }
            """, "cannot be assigned");
    }

    private static void AssertCompileError(string sourceText, string expectedMessage)
    {
        var source = Path.Combine(Path.GetTempPath(), $"self_error_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, sourceText);

        try
        {
            var error = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(source));
            Assert.Contains(expectedMessage, error.Message);
        }
        finally
        {
            File.Delete(source);
        }
    }
}
