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

    private static Assembly Compile(string source, params string[] mixins)
    {
        var path = Path.Combine(Path.GetTempPath(), $"visitor_{Guid.NewGuid():N}.scs");
        File.WriteAllText(path, source);

        try
        {
            var files = mixins.Select(name => CompilerRunner.BaseMixinSources.Single(file => Path.GetFileName(file) == name));
            return Assembly.LoadFrom(CompilerRunner.CompileWith([path, .. files]));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string CompileError(string source) =>
        Assert.ThrowsAny<Exception>(() => Compile(source, "Visitor.scs")).Message;

    private static List<string> SignaturesOf(Assembly assembly, string typeName) =>
        assembly.GetTypes().Single(type => type.Name == typeName).GetMethods()
            .Where(method => method.Name == "Visit")
            .Select(method => $"{method.GetParameters().Single().ParameterType.Name}:{method.ReturnType.Name}")
            .Order(StringComparer.Ordinal)
            .ToList();

    [Theory]
    [InlineData("", "Call:Void,Literal:Void")]
    [InlineData("(result: i32)", "Call:Int32,Literal:Int32")]
    [InlineData("(result: string, fallback: true)", "Call:String,Literal:String,Object:String")]
    [InlineData("(fallback: true)", "Call:Void,Literal:Void,Object:Void")]
    [InlineData("(result: Literal)", "Call:Literal,Literal:Literal")]
    public void Arguments_ChooseTheResultAndTheFallback(string arguments, string expected)
    {
        var assembly = Compile($$"""
            class Literal { }
            class Call { }
            interface IMyVisitor includes Visitor<Literal, Call>{{arguments}} { }
            func main() { }
            """, "Visitor.scs");

        Assert.Equal(expected, string.Join(',', SignaturesOf(assembly, "IMyVisitor")));
    }

    [Fact]
    public void ADeclaredVisit_ReplacesTheGeneratedOneOfItsNodeType()
    {
        var assembly = Compile("""
            class Literal { }
            class Call { }
            interface IMyVisitor includes Visitor<Literal, Call> { func Visit(node: Call) -> string; }
            func main() { }
            """, "Visitor.scs");

        Assert.Equal(["Call:String", "Literal:Void"], SignaturesOf(assembly, "IMyVisitor"));
    }

    [Theory]
    [InlineData("List<i32>")]
    [InlineData("System.Collections.Generic.List<i32>")]
    [InlineData("Dictionary<string, List<i32>>")]
    [InlineData("Box<Literal>")]
    [InlineData("i32[]")]
    public void AGenericResult_IsTheReturnType(string result)
    {
        var assembly = Compile($$"""
            import System.Collections.Generic;

            class Box<T> { }
            class Literal { }
            interface IMyVisitor includes Visitor<Literal>(result: {{result}}, fallback: true) { }

            class Impl : IMyVisitor
            {
                public func Visit(node: Literal) -> {{result}} { throw System.NotSupportedException::new(); }
                public func Visit(node: obj) -> {{result}} { throw System.NotSupportedException::new(); }
            }

            func main() { }
            """, "Visitor.scs");

        var expected = assembly.GetTypes().Single(type => type.Name == "Impl").GetMethods()
            .First(method => method.Name == "Visit").ReturnType;
        var returned = assembly.GetTypes().Single(type => type.Name == "IMyVisitor").GetMethods()
            .Select(method => method.ReturnType).ToList();

        Assert.Equal(2, returned.Count);
        Assert.All(returned, type => Assert.Equal(expected.ToString(), type.ToString()));
        Assert.NotEqual(typeof(void), expected);
    }
    [Fact]
    public void AResult_IsReturnedThroughVisitorDispatch()
    {
        var assembly = Compile("""
            public class Literal includes VisitorDispatch<IMyVisitor, i32> { }
            public class Call includes VisitorDispatch<IMyVisitor, i32> { }
            public interface IMyVisitor includes Visitor<Literal, Call>(result: i32) { }

            public class Numbers : IMyVisitor
            {
                public func Visit(node: Literal) -> i32 { return 1; }
                public func Visit(node: Call) -> i32 { return 2; }
            }

            public func run() -> i32
            {
                let visitor = Numbers::new();
                return Literal::new().Accept(visitor) * 10 + Call::new().Accept(visitor);
            }

            func main() { }
            """, "Visitor.scs", "VisitorDispatch.scs");

        var run = CompilerRunner.ProgramGlobals(assembly).GetMethod("run")!;
        Assert.Equal(12, run.Invoke(null, null));
    }

    [Fact]
    public void TheVisitor_MayStandBeforeItsNodeTypes()
    {
        var assembly = Compile("""
            interface IMyVisitor includes Visitor<Literal, Call> { }
            class Literal { }
            class Call { }
            class Both : IMyVisitor
            {
                public func Visit(node: Literal) { }
                public func Visit(node: Call) { }
            }
            func main() { }
            """, "Visitor.scs");

        Assert.Equal(2, assembly.GetTypes().Single(type => type.Name == "Both").GetMethods()
            .Count(method => method.Name == "Visit" && method.IsVirtual));
    }

    [Fact]
    public void AMissingOverload_IsReported() =>
        Assert.Contains("Visit", CompileError("""
            class Literal { }
            class Call { }
            interface IMyVisitor includes Visitor<Literal, Call> { }
            class Partial : IMyVisitor { public func Visit(node: Literal) { } }
            func main() { }
            """));

    [Fact]
    public void ARepeatedNodeType_IsRejected() =>
        Assert.Contains("more than once", CompileError("""
            class Literal { }
            interface IMyVisitor includes Visitor<Literal, Literal> { }
            func main() { }
            """));

    [Theory]
    [InlineData("class Target includes Visitor<Literal> { }")]
    [InlineData("struct Target includes Visitor<Literal> { }")]
    [InlineData("enum Target includes Visitor<Literal> { A }")]
    public void OtherTargets_AreRejected(string target) =>
        Assert.Contains("fits interface", CompileError($$"""
            class Literal { }
            {{target}}
            func main() { }
            """));
}
