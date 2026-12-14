namespace Socordia.Core.CompilerService.Templates;

// What a member of a mixin is, so a tool can tell a field from a function without reading the code.
public enum MixinMemberKind
{
    Field,
    Property,
    Function,
    Indexer,

    // An `implement SELF { … }` block, whose members join the target's implementation of it.
    Implementation,

    Other
}
