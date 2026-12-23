namespace Socordia.CodeAnalysis.Macros;

// The quoted source a typed macro body expands to, together with the bindings that match_node patterns produced.
public sealed class CompileTimeExpansion
{
    public CompileTimeExpansion(string source, IReadOnlyDictionary<string, string> bindings)
    {
        Source = source;
        Bindings = bindings;
    }

    public string Source { get; }
    public IReadOnlyDictionary<string, string> Bindings { get; }
}
