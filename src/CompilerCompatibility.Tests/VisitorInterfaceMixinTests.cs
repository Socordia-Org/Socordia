using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// `Visitor<...TNode>` gives an interface one `Visit` overload per node type named in the include.
public class VisitorInterfaceMixinTests
{
    private static Type[] VisitParametersOf(string source, string typeName)
    {
        var path = Path.Combine(Path.GetTempPath(), $"visitor_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, source);

        try
        {
            var mixin = CompilerRunner.BaseMixinSources.Single(file => Path.GetFileName(file) == "Visitor.scs");
            var assembly = Assembly.LoadFrom(CompilerRunner.CompileWith([path, mixin]));
            var type = assembly.GetTypes().Single(candidate => candidate.Name == typeName);

            return type.GetMethods()
                .Where(method => method.Name == "Visit")
                .Select(method => method.GetParameters().Single().ParameterType)
                .ToArray();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ThreeNodeTypes_GiveTheInterfaceOneVisitPerType()
    {
        var parameters = VisitParametersOf("""
            class Literal { }
            class Call { }
            class Expr { }

            interface IMyVisitor includes Visitor<Literal, Call, Expr> { }

            func main() { }
            """, "IMyVisitor");

        Assert.Equal(3, parameters.Length);
        Assert.Contains(parameters, type => type.Name == "Literal");
        Assert.Contains(parameters, type => type.Name == "Call");
        Assert.Contains(parameters, type => type.Name == "Expr");
    }
}
