using Xunit;

namespace CompilerCompatibility.Tests;

// A mixin that repeats over the properties of a type is applied to a type of a referenced library. The type is not declared
// in the compilation, so its members are read from the library's metadata.
public class ReferencedTypeMixinTests
{
    [Fact]
    public void MixinOverReferencedProperties_ExpandsWithoutTheDeclaration()
    {
        var source = Path.Combine(Path.GetTempPath(), $"refmixin_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            public mixin Names for class, struct
            {
                implement SELF
                {
                    func Names() -> none
                    {
                        $properties { }
                    }
                }
            }

            implement Socordia.CodeAnalysis.Mixins.Templates.Syntax.EnumValue includes Names;

            func main() -> none
            {
            }
            """);

        // The reference is an ordinary library the test process already has, which declares the type.
        // The type has properties of simple types, so the generated code needs no import of another namespace.
        var reference = typeof(Socordia.CodeAnalysis.Mixins.Templates.Syntax.EnumValue).Assembly.Location;
        var type = typeof(Socordia.CodeAnalysis.Mixins.Templates.Syntax.EnumValue).Namespace!;

        var output = CompilerRunner.Compile(source, reference, type, null);

        Assert.True(File.Exists(output));
    }

    // A mixin can check the name of the type it is applied to: the body stands only for types whose name starts with the prefix.
    [Fact]
    public void TypeCondition_StandsOnlyForTypesWithThePrefix()
    {
        var source = Path.Combine(Path.GetTempPath(), $"typecond_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            public mixin Tagged for class, struct
            {
                implement SELF
                {
                    func Tagged() -> none
                    {
                        $if $type.StartsWith("Socordia.CodeAnalysis.Mixins.Templates.Syntax") { }
                    }
                }
            }

            implement Socordia.CodeAnalysis.Mixins.Templates.Syntax.EnumValue includes Tagged;

            func main() -> none
            {
            }
            """);

        var reference = typeof(Socordia.CodeAnalysis.Mixins.Templates.Syntax.EnumValue).Assembly.Location;
        var type = typeof(Socordia.CodeAnalysis.Mixins.Templates.Syntax.EnumValue).Namespace!;

        var output = CompilerRunner.Compile(source, reference, type, null);

        Assert.True(File.Exists(output));
    }

    [Fact]
    public void TypeCondition_ChangesTheGeneratedCodePerType()
    {
        var source = Path.Combine(Path.GetTempPath(), $"typecond_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            public mixin Kind for class
            {
                implement SELF
                {
                    func Kind() -> i32
                    {
                        let mut result = 2;
                        $if $type.StartsWith("Pt") { result = 1; }
                        return result;
                    }
                }
            }

            public class PtBox includes Kind { }
            public class Other includes Kind { }
            """);

        var assembly = System.Reflection.Assembly.LoadFrom(
            CompilerRunner.CompileWith([source], "--library", "--root-namespace", "TypeConditionOut"));

        int Kind(string name)
        {
            var type = assembly.GetTypes().Single(candidate => candidate.Name == name);
            return (int)type.GetMethod("Kind")!.Invoke(Activator.CreateInstance(type), null)!;
        }

        Assert.Equal(1, Kind("PtBox"));
        Assert.Equal(2, Kind("Other"));
    }

    [Fact]
    public void DeconstructOverValueTuple_ReadsItsElementsAsProperties()
    {
        var source = Path.Combine(Path.GetTempPath(), $"refmixin_{Guid.NewGuid():N}.scs");
        File.WriteAllText(source, """
            import Socordia.Base.Mixins;

            implement System.ValueTuple<T1, T2> includes Deconstruct;

            func main() -> none
            {
            }
            """);

        // The mixin comes from Socordia.Base; the tuple is a framework type found through the runtime's core library.
        var baseLibrary = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "Socordia.Base", "bin", "Debug", "net11.0", "Socordia.Base.dll"));

        var output = CompilerRunner.Compile(source, baseLibrary, "System", null);

        Assert.True(File.Exists(output));
    }
}
