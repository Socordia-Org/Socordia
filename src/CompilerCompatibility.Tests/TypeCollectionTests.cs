using System.Collections.Immutable;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `#typesWithAttribute(Marker)` collects the types of the compilation that carry the marker attribute, in declaration
// order, into a Type[].
public class TypeCollectionTests
{
    private static string Source(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"typecoll_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, text);

        return path;
    }

    [Fact]
    public void MarkedTypes_AreCollectedInDeclarationOrder()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            import System;
            import System.Collections.Immutable;

            class CommandAttribute : Attribute { }

            @Command
            public struct Hello { }

            @Command
            public struct Bye { }

            public struct Helper { }

            public func allCommands() -> Type[] {
                return #typesWithAttribute(Command);
            }

            func main() { }
            """)], "--root-namespace", "TypeCollectOut"));

        var globals = CompilerRunner.ProgramGlobals(assembly);
        var result = (ImmutableArray<Type>)globals.GetMethod("allCommands", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        Assert.Equal(["Hello", "Bye"], result.Select(type => type.Name));
    }

    // `System.Collections.Immutable` is imported by default, so a program names ImmutableArray without an import.
    [Fact]
    public void ImmutableArray_IsAvailableWithoutAnImport()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            import System;

            public func empty() -> i32[] {
                return [];
            }

            func main() { }
            """)], "--root-namespace", "DefaultImmutableOut"));

        var result = CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("empty", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);

        Assert.Equal(0, ((System.Collections.IEnumerable)result!).Cast<object>().Count());
    }

    // `i32[]` is an immutable array, so an empty `[]` for it is the shared ImmutableArray<int>.Empty, not a new array.
    [Fact]
    public void EmptyLiteral_ForArrayType_UsesImmutableEmpty()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            public func empty() -> i32[] {
                return [];
            }

            func main() { }
            """)], "--root-namespace", "EmptyArrayOut"));

        var result = (ImmutableArray<int>)CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("empty", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        Assert.True(result.Equals(ImmutableArray<int>.Empty));
    }

    // `mut i32[]` is a mutable CLR array, so an empty `[]` for it is the shared Array.Empty<int>(), not a new array.
    [Fact]
    public void EmptyLiteral_ForMutableArray_UsesArrayEmpty()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            public func empty() -> mut i32[] {
                return [];
            }

            func main() { }
            """)], "--root-namespace", "EmptyMutableArrayOut"));

        var result = (int[])CompilerRunner.ProgramGlobals(assembly)
            .GetMethod("empty", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        Assert.Same(Array.Empty<int>(), result);
    }

    // `references: true` also collects the marked types of referenced assemblies, after those of the program. Without
    // it, the types of a referenced assembly are not collected.
    [Fact]
    public void References_CollectsMarkedTypesOfReferencedAssemblies()
    {
        var library = CompilerRunner.CompileLibrary(Source("""
            import System;

            class CommandAttribute : Attribute { }

            @Command
            public class Shared { }
            """), "SharedLibOut");

        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            import System;
            import System.Collections.Immutable;

            class CommandAttribute : Attribute { }

            public func fromLibrary() -> Type[] {
                return #typesWithAttribute(Command, references: true);
            }

            public func withoutLibrary() -> Type[] {
                return #typesWithAttribute(Command);
            }

            func main() { }
            """)], "--reference", library, "--root-namespace", "ReferencesOut"));

        // The program refers to the library, so the library is loaded before the program's methods run.
        Assembly.LoadFrom(library);

        var globals = CompilerRunner.ProgramGlobals(assembly);
        var with = (ImmutableArray<Type>)globals.GetMethod("fromLibrary", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;
        var without = (ImmutableArray<Type>)globals.GetMethod("withoutLibrary", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        Assert.Equal(["Shared"], with.Select(type => type.Name));
        Assert.Empty(without);
    }

    // `arg: "build"` keeps only the marked types whose marker's first argument is that constant.
    [Fact]
    public void Arg_KeepsOnlyTypesWhoseMarkerArgumentMatches()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            import System;
            import System.Collections.Immutable;

            class CommandAttribute : Attribute {
                constructor(name: string) { }
            }

            @Command("build")
            public class Build { }

            @Command("test")
            public class Test { }

            public func builds() -> Type[] {
                return #typesWithAttribute(Command, arg: "build");
            }

            func main() { }
            """)], "--root-namespace", "ArgOut"));

        var globals = CompilerRunner.ProgramGlobals(assembly);
        var result = (ImmutableArray<Type>)globals.GetMethod("builds", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        Assert.Equal(["Build"], result.Select(type => type.Name));
    }

    // `implements: IWidget` keeps only the marked types that implement that interface.
    [Fact]
    public void Implements_KeepsOnlyTypesImplementingTheInterface()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            import System;
            import System.Collections.Immutable;

            interface IWidget { }

            class CommandAttribute : Attribute { }

            @Command
            public class Hello : IWidget { }

            @Command
            public class Bye { }

            public func widgets() -> Type[] {
                return #typesWithAttribute(Command, implements: IWidget);
            }

            func main() { }
            """)], "--root-namespace", "ImplementsOut"));

        var globals = CompilerRunner.ProgramGlobals(assembly);
        var result = (ImmutableArray<Type>)globals.GetMethod("widgets", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        Assert.Equal(["Hello"], result.Select(type => type.Name));
    }

    // `inNamespace: "..."` keeps only the marked types whose namespace is the one named.
    [Fact]
    public void InNamespace_KeepsOnlyTypesOfThatNamespace()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            import System;
            import System.Collections.Immutable;

            class CommandAttribute : Attribute { }

            @Command
            public struct Hello { }

            public func inRoot() -> Type[] {
                return #typesWithAttribute(Command, inNamespace: "InNamespaceOut");
            }

            func main() { }
            """)], "--root-namespace", "InNamespaceOut"));

        var globals = CompilerRunner.ProgramGlobals(assembly);
        var result = (ImmutableArray<Type>)globals.GetMethod("inRoot", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        Assert.Equal(["Hello"], result.Select(type => type.Name));
    }

    // A type that inherits the interface through its base class is collected too.
    [Fact]
    public void Implements_IncludesTypesInheritingTheInterface()
    {
        var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([Source("""
            import System;
            import System.Collections.Immutable;

            interface IWidget { }

            class BaseWidget : IWidget { }

            class CommandAttribute : Attribute { }

            @Command
            public class Derived : BaseWidget { }

            public func widgets() -> Type[] {
                return #typesWithAttribute(Command, implements: IWidget);
            }

            func main() { }
            """)], "--root-namespace", "InheritedImplementsOut"));

        var globals = CompilerRunner.ProgramGlobals(assembly);
        var result = (ImmutableArray<Type>)globals.GetMethod("widgets", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null)!;

        Assert.Equal(["Derived"], result.Select(type => type.Name));
    }
}