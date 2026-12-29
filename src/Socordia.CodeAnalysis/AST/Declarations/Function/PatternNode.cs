namespace Socordia.CodeAnalysis.AST.Declarations;

// One part of a parameter pattern: a name when it is a leaf, or the parts of a parenthesised group when it is a node.
public sealed class PatternNode(string? name, IReadOnlyList<PatternNode> parts)
{
    public string? Name { get; } = name;

    public IReadOnlyList<PatternNode> Parts { get; } = parts;

    public bool IsLeaf => Name is not null;

    // Every name in the pattern, in the order they are written.
    public IEnumerable<string> Flatten() =>
        IsLeaf ? [Name!] : Parts.SelectMany(part => part.Flatten());
}
