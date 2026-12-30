using System.Linq.Expressions;

namespace CompilerCompatibility.Tests;

// A C# library with tree parameters. The test assembly is passed to the compiler as a reference.
public class TreeLibrary
{
    public TreeLibrary()
    {
    }

    public TreeLibrary(Expression<Func<int>> tree) => Text = tree.Body.ToString();

    public string Text { get; } = "";

    public static int Evaluate(Expression<Func<int>> tree) => tree.Compile()();

    public static bool Matches(Expression<Func<int, bool>> predicate, int value) => predicate.Compile()(value);

    public int Run(Expression<Func<int>> tree) => tree.Compile()();
}
