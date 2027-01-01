namespace Socordia.CodeAnalysis.Parsing;

// The limits of a parse and of the expansion that follows it. The expanders parse generated code themselves, so the
// options of the surrounding call are ambient: `Use` makes them apply to every parse until the scope is disposed.
public sealed class ParseOptions
{
    private static readonly AsyncLocal<ParseOptions?> Ambient = new();

    public static ParseOptions Default { get; } = new();

    public static ParseOptions Current => Ambient.Value ?? Default;

    // Steps the parser may take per token of the input before it counts as stuck.
    public int TokenBudget { get; init; } = 1000;

    public int MaxDepth { get; init; } = 256;

    // The number of characters the mixins or macros of one compilation unit may generate.
    public int MaxExpansionSize { get; init; } = 8_000_000;

    public CancellationToken CancellationToken { get; init; }

    // A syntax tree is deeper than the nesting of its source, because a chain such as `a + b + c` nests to the left.
    public int MaxTreeDepth => MaxDepth * 4;

    public static IDisposable Use(ParseOptions options)
    {
        var previous = Ambient.Value;
        var scope = new ParseOptionsScope(() => Ambient.Value = previous);
        Ambient.Value = options;
        return scope;
    }
}
