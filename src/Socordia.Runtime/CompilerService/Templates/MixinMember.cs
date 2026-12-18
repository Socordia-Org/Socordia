namespace Socordia.Core.CompilerService.Templates;

// A member the mixin generates for every type that includes it.
public sealed class MixinMember(MixinMemberKind kind, Fragment[] body, GraphNode? graph = null)
{
    public MixinMemberKind Kind { get; } = kind;

    public Fragment[] Body { get; } = body;

    // The syntax tree of the member, when the compiler kept every placeholder in it. A template written before the
    // graph existed has none, and the expansion renders the fragments as text.
    public GraphNode? Graph { get; } = graph;
}