using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.Semantics;
using Socordia.Semantics.Library;
using Socordia.Semantics.Symbols;
using Xunit;

namespace CompilerCompatibility.Tests;

// The shared semantic model answers the compiler's binding questions over parsed units without emitting code.
public class SemanticModelTests
{
    private static (CompilationUnit Unit, SemanticModel Model) Parse(string text)
    {
        var unit = CompilationUnit.FromText("model.scs", text.Replace("\r\n", "\n"));
        return (unit, new SemanticCompilation([unit]).GetModel(unit));
    }

    [Fact]
    public void ResolveName_ResolvesALocalVariable()
    {
        const string text = """
            func main() {
                let count = 3;
                let copy = count;
            }
            """;
        var (unit, model) = Parse(text);
        var main = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var statements = main.Body!.Children.OfType<VariableStatement>().ToList();
        var identifier = (Identifier)statements[1].Initializer;

        var info = model.GetSymbolInfo(identifier);

        Assert.Equal("count", info.Symbol?.Name);
        Assert.Equal(BindingResult.Success, info.Result);
    }

    [Fact]
    public void GetTypeInfo_ReadsTheInitializerType()
    {
        const string text = """
            func main() {
                let count = 3;
            }
            """;
        var (unit, model) = Parse(text);
        var main = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var variable = main.Body!.Children.OfType<VariableStatement>().Single();

        var info = model.GetTypeInfo(variable.Initializer);

        Assert.Equal("i32", info.Type?.Display);
    }

    [Fact]
    public void GetTypeInfo_ReportsImplicitConversionInInitializerReturnAndArgument()
    {
        var (unit, model) = Parse("""
            func wide(value: i64) -> i64 { return 2; }
            func main() {
                let converted: i64 = 3;
                let invalid: string = 5;
                let call = wide(7);
            }
            """);
        var functions = unit.Declarations.Children.OfType<FunctionDefinition>().ToArray();
        var statements = functions[1].Body!.Children.OfType<VariableStatement>().ToArray();
        var returned = functions[0].Body!.Children.OfType<ReturnStatement>().Single().Value;
        var argument = ((CallExpression)statements[2].Initializer).Arguments.Single();
        foreach (var expression in new[] { statements[0].Initializer, returned, argument })
        {
            var type = model.GetTypeInfo(expression);
            Assert.Equal("i32", type.Type?.Display);
            Assert.Equal("i64", type.ConvertedType?.Display);
        }

        Assert.Equal("i32", model.GetTypeInfo(statements[1].Initializer).ConvertedType?.Display);
    }

    [Fact]
    public void GetTypeInfo_UsesTheReturnTypeOfTheSelectedOverload()
    {
        var (unit, model) = Parse("""
            func parse(input: i32) -> i32 { return input; }
            func parse(input: string) -> string { return input; }
            func main() { let value = parse("text"); }
            """);
        var main = unit.Declarations.Children.OfType<FunctionDefinition>().Last();
        var initializer = main.Body!.Children.OfType<VariableStatement>().Single().Initializer;

        Assert.Equal("string", model.GetTypeInfo(initializer).Type?.Display);
        Assert.Equal("string", model.GetTypeInfo(initializer.Parent).Type?.Display);
    }

    [Fact]
    public void GetTypeInfo_DoesNotMakeUpAnOverloadReturnForAnInvalidCall()
    {
        var (unit, model) = Parse("""
            func parse(input: i32) -> i32 { return input; }
            func main() { let invalid = parse("text"); }
            """);
        var main = unit.Declarations.Children.OfType<FunctionDefinition>().Last();
        var initializer = main.Body!.Children.OfType<VariableStatement>().Single().Initializer;

        Assert.Null(model.GetTypeInfo(initializer).Type);
    }

    [Fact]
    public void GetTypeInfo_UsesTheQualifiedSourceDefinitionAndGenericArgumentsAsIdentity()
    {
        var left = CompilationUnit.FromText("left.scs", "module Left;\nclass Box<T> {}\n");
        var right = CompilationUnit.FromText("right.scs", "module Right;\nclass Box<T> {}\n");
        var use = CompilationUnit.FromText("use.scs", """
            module Left;
            func first() -> Box<i32> { return 1; }
            func same() -> Left.Box<i32> { return 1; }
            func differentModule() -> Right.Box<i32> { return 1; }
            func differentArgument() -> Box<string> { return 1; }
            """);
        var model = new SemanticCompilation([left, right, use]).GetModel(use);
        var types = use.Declarations.Children.OfType<FunctionDefinition>().Select(node => model.GetTypeInfo(node).Type).ToArray();

        Assert.NotNull(types[0]?.Declaration);
        Assert.Equal(types[0], types[1]);
        Assert.Equal(types[0]!.GetHashCode(), types[1]!.GetHashCode());
        Assert.NotNull(types[2]?.Declaration);
        Assert.NotEqual(types[0], types[2]);
        Assert.NotEqual(types[0], types[3]);
    }

    [Fact]
    public void GetTypeInfo_DisjunctionIdentityIgnoresMemberOrder()
    {
        var (unit, model) = Parse("""
            func first() -> string | i32 { return 1; }
            func second() -> i32 | string { return 1; }
            """);
        var types = unit.Declarations.Children.OfType<FunctionDefinition>()
            .Select(node => model.GetTypeInfo(node).Type!).ToArray();

        Assert.NotEqual(types[0].Display, types[1].Display);
        Assert.Equal(types[0], types[1]);
        Assert.Equal(types[0].GetHashCode(), types[1].GetHashCode());
    }

    [Fact]
    public void GetMembers_OffersTheMembersOfADeclaredType()
    {
        const string text = """
            class Point {
                public let X: i32;
                public func GetX() -> i32 { return self.X; }
            }
            """;
        var (_, model) = Parse(text);

        var members = model.GetMembers(TypeSymbol.FromName("Point", TypeSymbolKind.Class)).Members;

        Assert.Contains(members, member => member.Name == "X");
        Assert.Contains(members, member => member.Name == "GetX");
    }

    [Fact]
    public void GetFunctionOverloads_OffersAllPrintOverloads()
    {
        var (_, model) = Parse("func main() { print(\"hi\"); }\n");

        var overloads = model.GetFunctionOverloads("print");

        Assert.True(overloads.Count > 1);
        Assert.All(overloads, overload => Assert.Equal("print", overload.Name));
    }

    [Fact]
    public void GetOverloads_SelectsTheCalledPrintOverload()
    {
        const string text = """
            func main() {
                let value = print("hi");
            }
            """;
        var (unit, model) = Parse(text);
        var main = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var variable = main.Body!.Children.OfType<VariableStatement>().Single();
        var call = (CallExpression)variable.Initializer;

        var result = model.GetOverloads(call);

        Assert.Equal(BindingResult.Success, result.Result);
        Assert.Equal("print", result.Selected?.Name);
        Assert.Single(result.Parameters);
    }

    [Fact]
    public void ResolveName_ResolvesAFunctionFromAnotherUnit()
    {
        var first = CompilationUnit.FromText("helper.scs", "func Helper() -> i32 { return 1; }\n");
        var second = CompilationUnit.FromText("main.scs", "func main() { let value = Helper(); }\n");
        var compilation = new SemanticCompilation([first, second]);
        var model = compilation.GetModel(second);

        var info = model.ResolveName(null, "Helper");

        Assert.Equal("Helper", info.Symbol?.Name);
        Assert.Equal(BindingResult.Success, info.Result);
    }

    [Fact]
    public void IncompleteCode_ReportsIncompleteBinding()
    {
        var (_, model) = Parse("""
            func main() {
                let value = Point::new(1, ;
            }
            """);

        var missing = model.ResolveName(null, "NoSuchTypeAnywhere_XYZ");
        var members = model.GetMembers(TypeSymbol.FromName("NoSuchTypeAnywhere_XYZ"));

        Assert.Equal(BindingResult.Incomplete, missing.Result);
        Assert.Empty(members.Members);
        Assert.Equal(BindingResult.Error, members.Result);
    }

    [Fact]
    public void GetTypeInfo_ReportsADisjunctionWithItsMembers()
    {
        const string text = """
            class Widget { }

            func make() -> Widget | i32 {
                return 7;
            }
            """;
        var (unit, model) = Parse(text);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();

        var info = model.GetTypeInfo(function);

        Assert.Equal("Widget | i32", info.Type?.Display);
        Assert.Equal("Widget | i32", info.Type?.Name);
        Assert.Equal(TypeSymbolKind.Disjunction, info.Type?.Kind);
        Assert.Equal(new[] { "Widget", "i32" }, info.Type!.Members.Select(member => member.Display));
        Assert.Equal(new[] { TypeSymbolKind.Class, TypeSymbolKind.Primitive },
            info.Type.Members.Select(member => member.Kind));
    }

    [Fact]
    public void GetTypeInfo_ReportsTheDeclaredDisjunctionOfAVariable()
    {
        const string text = """
            func main() {
                let value: string | i32 = 7;
            }
            """;
        var (unit, model) = Parse(text);
        var main = unit.Declarations.Children.OfType<FunctionDefinition>().Single();
        var variable = main.Body!.Children.OfType<VariableStatement>().Single();

        var info = model.GetTypeInfo(variable);

        Assert.Equal("string | i32", info.Type?.Display);
        Assert.Equal(TypeSymbolKind.Disjunction, info.Type?.Kind);
        Assert.Equal(new[] { "string", "i32" }, info.Type!.Members.Select(member => member.Display));
        Assert.All(info.Type.Members, member => Assert.Equal(TypeSymbolKind.Primitive, member.Kind));
    }

    [Fact]
    public void GetTypeInfo_ReportsANestedDisjunctionWithItsInnerMembers()
    {
        const string text = """
            func accept(value: (string | i32) | bool) -> (string | i32) | bool {
                return value;
            }
            """;
        var (unit, model) = Parse(text);
        var function = unit.Declarations.Children.OfType<FunctionDefinition>().Single();

        var info = model.GetTypeInfo(function);

        Assert.Equal("(string | i32) | bool", info.Type?.Display);
        Assert.Equal(TypeSymbolKind.Disjunction, info.Type?.Kind);
        Assert.Equal(new[] { "string | i32", "bool" }, info.Type!.Members.Select(member => member.Display));
        Assert.Equal(TypeSymbolKind.Disjunction, info.Type.Members[0].Kind);
        Assert.Equal(new[] { "string", "i32" }, info.Type.Members[0].Members.Select(member => member.Display));
    }
}
