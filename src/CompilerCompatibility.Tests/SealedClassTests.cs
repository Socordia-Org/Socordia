using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A sealed class cannot be a base class. Inside its assembly any other class can inherit, and a class that is both abstract
// and sealed is an error, except for a static class, which the language already declares sealed and abstract.
public class SealedClassTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => Assembly.LoadFrom(
        CompilerRunner.Compile(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "sealed-classes.scs"),
            null, null, "SealedClassTestOut")));

    private static object? Call(string name) =>
        Compiled.Value.GetTypes().Single(type => type.Name == "Globals")
            .GetMethod(name, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

    [Fact]
    public void SealedClass_IsEmittedAsSealed()
    {
        var leaf = Compiled.Value.GetTypes().Single(type => type.Name == "Leaf");

        Assert.True(leaf.IsSealed);
    }

    // Inheritance inside the assembly works, and so does a static class: sound 1 + legs 4 + twice(3) 6 = 11.
    [Fact]
    public void InheritanceInsideTheAssembly_AndStaticClass_StillWork()
    {
        Assert.Equal(11, Call("probe"));
    }

    [Fact]
    public void InheritingFromASealedClass_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "inherit-sealed.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("Class 'Child' cannot inherit from sealed class 'Leaf'", ex.Message, StringComparison.Ordinal);
    }

    // A public class of a referenced library is a base class, and the derived class is a subclass of it at runtime.
    [Fact]
    public void PublicBaseFromAReferencedLibrary_IsInherited()
    {
        var library = CompilerRunner.CompileLibrary(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "library-base.scs"),
            "SealedLibrary");
        var program = CompilerRunner.CompileWith([Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "inherit-library.scs")],
            "--reference", library);

        Assert.Equal("SealedLibrary.Open", LoadDerived(program, library)?.BaseType?.FullName);
    }

    // A class that is not public in its library cannot be a base class from outside it.
    [Fact]
    public void InternalBaseFromAReferencedLibrary_IsReported()
    {
        var library = CompilerRunner.CompileLibrary(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "library-base.scs"),
            "SealedLibrary");
        var program = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "inherit-internal.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.CompileWith([program], "--reference", library));

        Assert.Contains("cannot inherit from 'Hidden': it is not public in its assembly", ex.Message, StringComparison.Ordinal);
    }

    // The base class lives in the library, so the program's assembly has to load it next to it.
    private static Type? LoadDerived(string program, string library)
    {
        var libraryAssembly = Assembly.LoadFrom(library);
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
            args.Name?.StartsWith("SealedLibrary,", StringComparison.Ordinal) == true ? libraryAssembly : null;

        return Assembly.LoadFrom(program).GetTypes().SingleOrDefault(type => type.Name == "Derived");
    }

    // A base name that is not in scope is an error. Before, it was dropped, and the class silently derived from Object.
    [Fact]
    public void UnknownBaseClass_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "unknown-base.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("Type 'NoSuchBase' not found", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AbstractSealedClass_IsReported()
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Errors", "abstract-sealed.scs");
        var ex = Assert.ThrowsAny<Exception>(() => CompilerRunner.Compile(fixture));

        Assert.Contains("Class 'Both' cannot be both abstract and sealed", ex.Message, StringComparison.Ordinal);
    }
}
