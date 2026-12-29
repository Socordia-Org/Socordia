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

            public func inRoot() -> ImmutableArray<Type> {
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
