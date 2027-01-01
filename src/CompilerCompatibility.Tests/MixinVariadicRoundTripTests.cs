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
