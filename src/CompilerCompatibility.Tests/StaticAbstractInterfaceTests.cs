using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// Static abstract interface members declare a static contract on the implementing type. A constrained type parameter
// dispatches to the static and the emitted metadata carries the MethodImpl that binds it.
public class StaticAbstractInterfaceTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Fixture("static-abstract-interface.scs"), null, null,
            "StaticAbstractInterfaceTestOut")));

    private static string Fixture(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", name);

    private static Type Named(string name) => Compiled.Value.GetTypes().Single(type => type.Name == name);

    private static object? Call(string name) =>
        Named("Globals").GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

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
    public void StaticAbstractInterfaceMember_HasStaticVirtualAbstractMetadata()
    {
        var contract = Named("IBase`1");
        var method = contract.GetMethod("Default", BindingFlags.Public | BindingFlags.Static)!;

        Assert.True(method.IsStatic);
        Assert.True(method.IsVirtual);
        Assert.True(method.IsAbstract);
        Assert.Equal(MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.Virtual
                     | MethodAttributes.Abstract | MethodAttributes.HideBySig, method.Attributes);
        Assert.True(contract.GetMethod("Parse", BindingFlags.Public | BindingFlags.Static)!.IsGenericMethodDefinition);
    }

    [Fact]
    public void ImplementingStaticMethod_HasNoVirtualFlags()
    {
        var method = Named("Number").GetMethod("Default", BindingFlags.Public | BindingFlags.Static)!;

        Assert.Equal(MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
            method.Attributes);
        Assert.False(method.IsVirtual);
        Assert.False(method.IsAbstract);
    }

    [Fact]
    public void ConstrainedStaticCalls_UsePositionalNamedInheritedAndGenericMembers()
    {
        Assert.Equal(31, Call("defaultResult"));
        Assert.Equal(31, Call("inheritedResult"));
        Assert.Equal(42, Call("combineResult"));
        Assert.Equal(3, Call("combineNamedResult"));
        Assert.Equal(11, Call("parseInferredResult"));
        Assert.Equal(11, Call("parseExplicitResult"));
        Assert.Equal("number", Call("labelResult"));
        Assert.Equal(31, Call("directResult"));
    }

    [Fact]
    public void MissingImplementation_IsReported()
    {
        var error = CompileError("""
            interface IZero<T> { static abstract func Zero() -> T; }
            class ZeroType : IZero<ZeroType> { let Marker: i32; }
            func main() { }
            """);

        Assert.Contains("does not implement static interface member", error.Message, StringComparison.Ordinal);
        Assert.Contains("Zero", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SignatureMismatch_IsReported()
    {
        var error = CompileError("""
            interface IZero<T> { static abstract func Zero() -> T; }
            class ZeroType : IZero<ZeroType> { let Marker: i32; }
            implement ZeroType
            {
                static func Zero() -> string { return "zero"; }
            }
            func main() { }
            """);

        Assert.Contains("does not match the signature of static interface member", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void InstanceMember_DoesNotSatisfyStaticContract()
    {
        var error = CompileError("""
            interface IZero<T> { static abstract func Zero() -> T; }
            class ZeroType : IZero<ZeroType> { let Marker: i32; }
            implement ZeroType
            {
                func Zero() -> i32 { return 0; }
            }
            func main() { }
            """);

        Assert.Contains("must implement static interface member", error.Message, StringComparison.Ordinal);
        Assert.Contains("instance member", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GenericInterfaceImplementation_IsValidatedWithSubstitutedTypes()
    {
        var error = CompileError("""
            interface IBox<T> { static abstract func Get() -> T; }
            class IntBox : IBox<i32> { let Marker: i32; }
            implement IntBox
            {
                static func Get() -> string { return "box"; }
            }
            func main() { }
            """);

        Assert.Contains("does not match the signature of static interface member", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void StaticAbstractOutsideInterface_IsReported()
    {
        var error = CompileError("""
            class Plain { let Marker: i32; }
            implement Plain
            {
                static abstract func Zero() -> i32;
            }
            func main() { }
            """);

        Assert.Contains("A static abstract member can only be declared in an interface", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void StaticInterfaceMemberWithoutAbstract_IsReported()
    {
        var error = CompileError("""
            interface IBad { static func Zero() -> i32; }
            func main() { }
            """);

        Assert.Contains("A static interface member must be declared 'abstract'", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void StaticAbstractInterfaceMemberWithBody_IsReported()
    {
        var error = CompileError("""
            interface IBad { static abstract func Zero() -> i32 { return 0; } }
            func main() { }
            """);

        Assert.Contains("A static abstract interface member cannot have a body", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void StaticCallWithoutConstraint_IsReported()
    {
        var error = CompileError("""
            interface IZero<T> { static abstract func Zero() -> T; }
            func zeroOf<T>() -> T { return T::Zero(); }
            func main() { }
            """);

        Assert.Contains("has no constraint declaring static function 'Zero'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StaticCallWithoutMatchingOverload_IsReported()
    {
        var error = CompileError("""
            interface IZero<T> { static abstract func Zero(value: i32) -> T; }
            func zeroOf<T>() -> T where T : IZero<T> { return T::Zero("wrong"); }
            func main() { }
            """);

        Assert.Contains("No matching static function 'Zero' on type parameter 'T'", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void DirectStaticCallThroughInterface_IsReported()
    {
        var error = CompileError("""
            interface IZero<T> { static abstract func Zero() -> T; }
            func fetch() -> i32 { return IZero<i32>::Zero(); }
            func main() { }
            """);

        Assert.Contains("Cannot call static interface member 'Zero' on interface", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void NamedDirectStaticCallThroughInterface_IsReported()
    {
        var error = CompileError("""
            interface ICombine { static abstract func Combine(left: i32, right: i32) -> i32; }
            func fetch() -> i32 { return ICombine::Combine(left: 1, right: 2); }
            func main() { }
            """);

        Assert.Contains("Cannot call static interface member 'Combine' on interface", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void StaticAbstractInterfaceMembers_RequireLanguageVersion3()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.CompileWith([Fixture("static-abstract-interface.scs")], "--lang-version", "2"));

        Assert.Contains("static abstract interface members requires language version 3 or later", ex.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void StaticAbstractInterfaceMembers_RequireTargetFramework7()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            CompilerRunner.CompileWith([Fixture("static-abstract-interface.scs")], "--target-framework", "net6.0"));

        Assert.Contains("static abstract interface members requires target framework net7.0 or later", ex.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void CSharpAndSocordia_ShareStaticAbstractContract()
    {
        var csharp = Path.Combine(AppContext.BaseDirectory, "CSharpSource.dll");
        var source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Reference",
            "static-abstract-interface-csharp.scs");
        var dll = CompilerRunner.CompileWith([source], "--output-type", "Library", "--reference", csharp);
        var csharpAssembly = Assembly.LoadFrom(csharp);
        var assembly = Assembly.LoadFrom(dll);
        var globals = CompilerRunner.ProgramGlobals(assembly);

        object? CallSocordia(string name) =>
            globals.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);

        Assert.Equal(23, CallSocordia("socordiaZero"));
        Assert.Equal("CSharpSource.CSharpZero", CallSocordia("csharpZero")!.GetType().FullName);
        Assert.Equal("CSharpSource.CSharpZero", CallSocordia("callCSharpGeneric")!.GetType().FullName);

        var socordiaZero = assembly.GetTypes().Single(type => type.Name == "SocordiaZero");
        var csharpZeroOf = csharpAssembly.GetType("CSharpSource.Source")!
            .GetMethod("ZeroOf", BindingFlags.Public | BindingFlags.Static)!
            .MakeGenericMethod(socordiaZero);
        var fromCSharp = csharpZeroOf.Invoke(null, null)!;

        Assert.Equal(socordiaZero, fromCSharp.GetType());
        Assert.Equal(23, socordiaZero.GetField("Value", BindingFlags.Instance | BindingFlags.Public)!.GetValue(fromCSharp));
    }
}
