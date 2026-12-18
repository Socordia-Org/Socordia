namespace Socordia.Core.CompilerService.Templates;

// The code of one `$code` side for the declared types it applies to: `*` fits every type, `*[]` every array.
public sealed class MixinRule(string side, string[] types, Fragment[] code, GraphNode? graph = null)
{
    public string Side { get; } = side;
    public string[] Types { get; } = types;

    // The code, with `$value` standing for the expression the placeholder was written with.
    public Fragment[] Code { get; } = code;

    // The code as a graph: a block of statements or one expression, with `$value` still in it. Null for a template
    // written before the graph.
    public GraphNode? Graph { get; } = graph;
}