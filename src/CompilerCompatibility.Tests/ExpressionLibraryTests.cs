using System.Reflection;
using Xunit;

namespace CompilerCompatibility.Tests;

// A function of a referenced C# library that takes `Expression<Func<T>>` receives an ordinary expression as a tree.
public class ExpressionLibraryTests
{
    private static readonly Lazy<Type> Globals = new(() =>
        CompilerRunner.ProgramGlobals(Assembly.LoadFrom(CompilerRunner.CompileWith(
            [Path.Combine(AppContext.BaseDirectory, "Fixtures", "Features", "expression-library.scs")],
            "--lang-version", "experimental", "--root-namespace", "ExpressionLibraryOut",
            "--reference", typeof(TreeLibrary).Assembly.Location,
            "--reference-namespace", typeof(TreeLibrary).Namespace!))));

    [Theory]
    [InlineData("staticArgument", 21)]
    [InlineData("instanceArgument", 42)]
    [InlineData("constructorArgument", "(2 + 3)")]
    [InlineData("lambdaArgument", true)]
    [InlineData("mutableArgument", 32)]
    [InlineData("mutableInLambda", 9)]
    public void LibraryFunction_ReceivesTheExpressionAsATree(string function, object expected) =>
        Assert.Equal(expected, Globals.Value.GetMethod(function, BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null));
}
