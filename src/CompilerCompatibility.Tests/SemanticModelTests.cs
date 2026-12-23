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
