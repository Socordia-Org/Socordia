using Cilica.AsmIO;

namespace SocordiaC.Compilation.Scoping;

public abstract class ScopeItem
{
    public required string Name { get; init; }

    public bool IsMutable { get; init; }
    public abstract TypeDesc Type { get; }

    // The tags the place carries. Reading an identifier of this scope item gives a value with these tags.
    public IReadOnlyList<TagDefinition> Tags { get; init; } = [];
}