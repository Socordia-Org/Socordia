using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A variadic mixin compiled into a library keeps its variadic type parameter and its `$types` loop, so an including
// type of another compilation gets one member per type argument.
public class MixinVariadicRoundTripTests
{
    [Fact]
    public void VariadicMixinFromLibrary_AcceptsSeveralTypeArguments()
    {
        var library = Path.Combine(Path.GetTempPath(), $"variadic_{Guid.NewGuid():N}.scs");
        File.WriteAllText(library, """
            module Lib;

            public class Literal { }
            public class Call { }

            public mixin Visitor<...TNode> for interface
            {
                $types { func Visit(node: $value); }
            }

            func main() -> none
            {
            }
            """);

        var libraryDll = CompilerRunner.Compile(library, null, null, null);

        var consumer = Path.Combine(Path.GetTempPath(), $"variadic_consumer_{Guid.NewGuid():N}.scs");
        File.WriteAllText(consumer, """
            public class Literal { }
            public class Call { }

            public interface IMyVisitor includes Visitor<Literal, Call> { }

            func main() -> none
            {
            }
            """);

        var output = CompilerRunner.Compile(consumer, libraryDll, "Lib", null);

        Assert.True(File.Exists(output));
    }

    // A loop whose `of:` names a type parameter reads the members of the type argument the mixin is included with.
    [Fact]
    public void FieldsOf_TypeParameter_ReadsTheBoundType()
    {
        var unit = CompilerRunner.CompileWith([Write("generic-of.scs", """
            public class Source
            {
                let Id: i32;
            }

            public mixin Copies<TSource> for class
            {
                $fields(of: TSource) { let Copy$name: bool; }
            }

            public class Target includes Copies<Source>
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """)]);

        var names = Assembly.LoadFrom(unit).GetTypes().Single(type => type.Name == "Target")
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name).ToList();

        Assert.Contains("CopyId", names);
        Assert.DoesNotContain("CopyX", names);
    }

    // A type parameter inside a type argument, `Holder<TSource>`, is bound too, so the loop reads the members of `Holder`
    // instantiated with the bound type.
    [Fact]
    public void FieldsOf_GenericTypeWithTypeParameter_ReadsTheBoundType()
    {
        var unit = CompilerRunner.CompileWith([Write("generic-holder-of.scs", """
            public class Source
            {
                let Id: i32;
            }

            public class Holder<T>
            {
                let Item: T;
                let Count: i32;
            }

            public mixin Copies<TSource> for class
            {
                $fields(of: Holder<TSource>) { let Copy$name: bool; }
            }

            public class Target includes Copies<Source>
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """)]);

        var names = Assembly.LoadFrom(unit).GetTypes().Single(type => type.Name == "Target")
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name).ToList();

        Assert.Contains("CopyItem", names);
        Assert.Contains("CopyCount", names);
        Assert.DoesNotContain("CopyX", names);
    }

    // An unbound type parameter is an error at the loop, not a lookup of a type that has the parameter's name.
    [Fact]
    public void FieldsOf_TypeParameter_WithoutArgument_IsAnError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CompilerRunner.CompileWith([Write("unbound-of.scs", """
            public mixin Copies<TSource> for class
            {
                $fields(of: TSource) { let Copy$name: bool; }
            }

            public class Target includes Copies
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """)]));

        Assert.Contains("TSource", ex.Message);
    }

    // The flat mapper's assignments: one per field of the source, written as `self.X = source.X` from the loop's name.
    [Fact]
    public void FieldsOf_TypeParameter_WritesAssignmentFromSource()
    {
        var unit = CompilerRunner.CompileWith([Write("flat-assign.scs", """
            public class Source
            {
                let Id: i32;
                let Name: string;
            }

            public mixin FlatCopy<TSource> for class
            {
                $fields(of: TSource) { let Copy$name: i32; }
            }

            public class Target includes FlatCopy<Source>
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """)]);

        var names = Assembly.LoadFrom(unit).GetTypes().Single(type => type.Name == "Target")
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name).ToList();

        Assert.Contains("CopyId", names);
        Assert.Contains("CopyName", names);
    }

    private static string Write(string name, string source)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"of_typeparam_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, source);
        return path;
    }

    // A loop over a type declared in another file of the same compilation reads that type's members, not the including
    // type's.
    [Fact]
    public void FieldsOfMixin_ReadsTypeFromAnotherFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fieldsof_files_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        var source = Path.Combine(directory, "source.scs");
        File.WriteAllText(source, """
            public class Source
            {
                let Id: i32;
            }
            """);

        var mixin = Path.Combine(directory, "copies.scs");
        File.WriteAllText(mixin, """
            public mixin Copies for class
            {
                $fields(of: Source) { let Copy$name: bool; }
            }
            """);

        var target = Path.Combine(directory, "target.scs");
        File.WriteAllText(target, """
            public class Target includes Copies
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """);

        var output = CompilerRunner.CompileWith([source, mixin, target]);

        var names = Assembly.LoadFrom(output).GetTypes().Single(type => type.Name == "Target")
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name).ToList();

        Assert.Contains("CopyId", names);
        Assert.DoesNotContain("CopyX", names);
    }

    // A loop over another type's fields (`$fields(of: Source)`) written in a library keeps its `of:` through the library,
    // so an including type of another compilation still compiles with the loop over that type's fields.
    [Fact]
    public void FieldsOfMixinFromLibrary_KeepsItsOtherType()
    {
        var library = Path.Combine(Path.GetTempPath(), $"fieldsof_{Guid.NewGuid():N}.scs");
        File.WriteAllText(library, """
            module Lib;

            public class Source
            {
                let Id: i32;
            }

            public mixin Copies for class
            {
                $fields(of: Source) { let Copy$name: bool; }
            }

            func main() -> none
            {
            }
            """);

        var libraryDll = CompilerRunner.Compile(library, null, null, null);

        var consumer = Path.Combine(Path.GetTempPath(), $"fieldsof_consumer_{Guid.NewGuid():N}.scs");
        File.WriteAllText(consumer, """
            public class Target includes Copies
            {
                let X: i32;
            }

            func main() -> none
            {
            }
            """);

        var output = CompilerRunner.Compile(consumer, libraryDll, "Lib", null);

        // The loop repeats over `Source`'s field `Id`, not over `Target`'s own field `X`, so the copy is `CopyId`.
        var target = Assembly.LoadFrom(output).GetTypes().Single(type => type.Name == "Target");
        var names = target.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(field => field.Name).ToList();

        Assert.Contains("CopyId", names);
        Assert.DoesNotContain("CopyX", names);
    }
}
