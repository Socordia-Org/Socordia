using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A variadic mixin takes any number of type arguments, and `$types` repeats its body once per argument.
public class MixinVariadicExpansionTests
{
    // Compiles the source and returns the names of the methods the named type declares.
    private static string[] MethodNamesOf(string source, string typeName)
    {
        var path = Path.Combine(Path.GetTempPath(), $"variadic_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, source);

        try
        {
            var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([path]));
            var type = assembly.GetTypes().Single(candidate => candidate.Name == typeName);

            return type.GetMethods().Select(method => method.Name).ToArray();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ThreeTypes_GenerateOneVisitPerType()
    {
        var overloads = MethodNamesOf("""
            class Literal { }
            class Call { }
            class Expr { }

            mixin Visitor<...TNode> for interface
            {
                $types(" ") { func Visit(node: $value); }
            }

            interface IMyVisitor includes Visitor<Literal, Call, Expr> { }

            func main() { }
            """, "IMyVisitor");

        Assert.Equal(3, overloads.Count(name => name == "Visit"));
    }

    [Fact]
    public void WithoutSeparator_GeneratesOneVisitPerType()
    {
        var overloads = MethodNamesOf("""
            class Literal { }
            class Call { }

            mixin Visitor<...TNode> for interface
            {
                $types { func Visit(node: $value); }
            }

            interface IMyVisitor includes Visitor<Literal, Call> { }

            func main() { }
            """, "IMyVisitor");

        Assert.Equal(2, overloads.Count(name => name == "Visit"));
    }

    [Fact]
    public void OneType_GeneratesOneVisit()
    {
        var overloads = MethodNamesOf("""
            class Literal { }

            mixin Visitor<...TNode> for interface
            {
                $types(" ") { func Visit(node: $value); }
            }

            interface IMyVisitor includes Visitor<Literal> { }

            func main() { }
            """, "IMyVisitor");

        Assert.Equal(1, overloads.Count(name => name == "Visit"));
    }

    [Fact]
    public void NoType_GeneratesNoVisit()
    {
        var overloads = MethodNamesOf("""
            mixin Visitor<...TNode> for interface
            {
                $types(" ") { func Visit(node: $value); }
            }

            interface IMyVisitor includes Visitor { }

            func main() { }
            """, "IMyVisitor");

        Assert.Equal(0, overloads.Count(name => name == "Visit"));
    }
}
