namespace Socordia.CodeAnalysis.AST.Expressions;

// `@name(args)`: a macro invocation, expanded before validation.
public class MacroCallExpression : AstNode
{
    public MacroCallExpression(Identifier callee, List<AstNode> arguments, List<string> sources, string? blockSource)
    {
        Children.Add(callee);
        Children.Add(arguments);
        Properties.Set(nameof(ArgumentSources), sources);
        Properties.Set(nameof(BlockSource), blockSource);
    }

    // The text between the braces of a trailing block argument, or null when the call has none.
    public string? BlockSource => Properties.GetOrDefault<string?>(nameof(BlockSource));

    public Identifier Callee => (Identifier)Children[0];
    public IEnumerable<AstNode> Arguments => Children.Skip(1);

    // The source text of each argument, in order. Expansion parses it again for every use of a parameter,
    // because a node can only have one parent.
    public IReadOnlyList<string> ArgumentSources => Properties.GetOrThrow<List<string>>(nameof(ArgumentSources));
}
