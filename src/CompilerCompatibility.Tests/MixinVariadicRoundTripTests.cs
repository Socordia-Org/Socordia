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
}
