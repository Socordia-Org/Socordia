using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `where T : ...` constraints on generic mixin type parameters are checked against the type arguments of the
// `includes` clause, with the same rules and messages as the constraints of a generic class.
public class GenericMixinConstraintTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "generic-mixin-constraints.scs"),
            null, null, "GenericMixinConstraintTestOut")));

    private static object? Call(string name) =>
        CompilerRunner.ProgramGlobals(Compiled.Value)
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    private static Exception CompileError(string text)
    {
        var source = Path.Combine(Path.GetTempPath(), $"scs_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, text);

        try
        {
            return Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([source]));
        }
        finally
        {
            File.Delete(source);
        }
    }

    [Fact]
    public void ConstraintSatisfyingTypeArguments_CompileAndRun()
    {
        Assert.Equal(5, Call("taggedMix"));
        Assert.Equal("text", Call("referenceMix"));
        Assert.Equal(7, Call("valueMix"));
        Assert.IsType(Compiled.Value.GetTypes().Single(type => type.Name == "Empty"), Call("newMix"));
        Assert.Equal(5, Call("pairMix"));
        Assert.Equal(1, Call("unmanagedMix"));
        Assert.Equal(8, Call("comparableMix"));
    }

    [Fact]
    public void ReferenceTypeConstraint_IsChecked()
    {
        var error = CompileError("""
            mixin ReferenceUser<T> for class where T : class
            {
                implement SELF { func Echo(value: T) -> T { return value; } }
            }
            class Holder includes Constructor, ReferenceUser<i32> { }
            func main() { }
            """);

        Assert.Contains("violates the 'class' constraint", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ValueTypeConstraint_IsChecked()
    {
        var error = CompileError("""
            mixin ValueUser<T> for class where T : struct
            {
                implement SELF { func Echo(value: T) -> T { return value; } }
            }
            class Holder includes Constructor, ValueUser<string> { }
            func main() { }
            """);

        Assert.Contains("violates the 'struct' constraint", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NewConstraint_IsChecked()
    {
        var error = CompileError("""
            mixin NewUser<T> for class where T : new()
            {
                implement SELF { func Make(value: T) -> T { return value; } }
            }
            class Holder includes Constructor, NewUser<string> { }
            func main() { }
            """);

        Assert.Contains("violates the 'new()' constraint", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InterfaceConstraint_IsChecked()
    {
        var error = CompileError("""
            interface IMarker { func Mark() -> i32; }
            class NotTagged { }
            mixin TaggedUser<T> for class where T : IMarker
            {
                implement SELF { func MarkOf(value: T) -> i32 { return value.Mark(); } }
            }
            class Holder includes Constructor, TaggedUser<NotTagged> { }
            func main() { }
            """);

        Assert.Contains("violates the constraint 'IMarker'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TypeParameterConstraint_IsChecked()
    {
        var error = CompileError("""
            interface IMarker { func Mark() -> i32; }
            class Tagged : IMarker includes Constructor { }
            implement Tagged { func Mark() -> i32 { return 5; } }
            mixin PairUser<T, U> for class where T : U
            {
                implement SELF { func First(value: T) -> T { return value; } }
            }
            class Holder includes Constructor, PairUser<IMarker, Tagged> { }
            func main() { }
            """);

        Assert.Contains("violates the constraint 'U'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnmanagedConstraint_RejectsReferenceTypes()
    {
        var error = CompileError("""
            mixin UnmanagedUser<T> for class where T : unmanaged
            {
                implement SELF { func Pass(value: T) -> T { return value; } }
            }
            class Holder includes Constructor, UnmanagedUser<string> { }
            func main() { }
            """);

        Assert.Contains("violates the 'unmanaged' constraint", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidConstraintDeclarations_AreReported()
    {
        var classAndStruct = CompileError("""
            mixin Bad<T> for class where T : class, struct
            {
                implement SELF { }
            }
            func main() { }
            """);
        Assert.Contains("cannot have both 'class' and 'struct'", classAndStruct.Message, StringComparison.Ordinal);

        var structAndNew = CompileError("""
            mixin Bad<T> for class where T : struct, new()
            {
                implement SELF { }
            }
            func main() { }
            """);
        Assert.Contains("cannot combine 'struct' and 'new()'", structAndNew.Message, StringComparison.Ordinal);

        var newNotLast = CompileError("""
            interface IMarker { func Mark() -> i32; }
            mixin Bad<T> for class where T : new(), IMarker
            {
                implement SELF { }
            }
            func main() { }
            """);
        Assert.Contains("must be the last constraint", newNotLast.Message, StringComparison.Ordinal);

        var unknownParameter = CompileError("""
            mixin Bad<T> for class where X : class
            {
                implement SELF { }
            }
            func main() { }
            """);
        Assert.Contains("not declared", unknownParameter.Message, StringComparison.Ordinal);

        var missingConstraint = CompileError("""
            mixin Bad<T> for class where T : Missing
            {
                implement SELF { }
            }
            class Holder includes Constructor, Bad<i32> { }
            func main() { }
            """);
        Assert.Contains("was not found", missingConstraint.Message, StringComparison.Ordinal);
    }
}
