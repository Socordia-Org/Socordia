using System.Collections.Immutable;
using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `#typesWithAttribute(Marker)` collects the types of the compilation that carry the marker attribute, in declaration
// order, into an ImmutableArray<Type>.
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

            public func allCommands() -> ImmutableArray<Type> {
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
}
