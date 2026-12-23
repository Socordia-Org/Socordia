namespace Socordia.Core.CompilerService.Templates;

// `$let name = $quote { … };` or `$const name = $quote { … };` - the body is inserted wherever `$splice(name)` stands.
public sealed class QuoteBinding(string name, bool isConst, Fragment[] body, GraphNode? graph = null) : Fragment
{
    public string Name { get; } = name;
    public bool IsConst { get; } = isConst;
    public Fragment[] Body { get; } = body;
    // The body as a graph of the syntax, when the compiler could build one; the text body stays the fallback.
    public GraphNode? Graph { get; } = graph;
}
