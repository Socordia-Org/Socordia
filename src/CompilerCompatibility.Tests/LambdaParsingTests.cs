using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Expressions;
using Xunit;

namespace CompilerCompatibility.Tests;

public class LambdaParsingTests
{
    [Fact]
    public void ParenthesizedParametersWithArrow_ParseAsLambda()
    {
        var unit = CompilationUnit.FromText("lambda.scs",
            "func Use() { let add = (a: i32, b: i32) => a + b; }");

        Assert.Empty(unit.Messages);
        var lambda = Assert.Single(Lambdas(unit));
        Assert.Equal(2, lambda.Parameters.Count());
        Assert.False(lambda.IsStatic);
    }

    [Fact]
    public void StaticPrefix_MarksLambdaAsStatic()
    {
        var unit = CompilationUnit.FromText("lambda.scs",
            "func Use() { let double = static (x: i32) => x * 2; }");

        Assert.Empty(unit.Messages);
        var lambda = Assert.Single(Lambdas(unit));
        Assert.True(lambda.IsStatic);
    }

    [Fact]
    public void ParenthesizedExpressionWithoutArrow_IsNotALambda()
    {
        var unit = CompilationUnit.FromText("group.scs", "func Use() -> i32 { return (1 + 2); }");

        Assert.Empty(unit.Messages);
        Assert.Empty(Lambdas(unit));
    }

    [Fact]
    public void Lambda_BoundToFunc_RunsWithParametersAndReturnsValue()
    {
        var ns = $"LambdaOut{Guid.NewGuid():N}";
        var dll = CompilerRunner.CompileLibrary(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "lambda.scs"), ns);
        var globals = System.Reflection.Assembly.LoadFrom(dll).GetType($"{ns}.Globals")!;

        var adder = (Func<int, int, int>)globals.GetMethod("make_adder")!.Invoke(null, null)!;
        Assert.Equal(5, adder(2, 3));

        var square = (Func<int, int>)globals.GetMethod("make_square")!.Invoke(null, null)!;
        Assert.Equal(49, square(7));
    }

    private static List<LambdaExpression> Lambdas(CompilationUnit unit)
    {
        var found = new List<LambdaExpression>();
        Collect(unit.Declarations, found);
        return found;
    }

    private static void Collect(AstNode node, List<LambdaExpression> found)
    {
        if (node is LambdaExpression lambda)
            found.Add(lambda);

        foreach (var child in node.Children)
            Collect(child, found);
    }
}
