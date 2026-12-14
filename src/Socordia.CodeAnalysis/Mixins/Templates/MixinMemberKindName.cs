namespace Socordia.CodeAnalysis.Mixins.Templates;

// The names of the members a mixin generates, as the model carries them. They match `MixinMemberKind` of the runtime,
// which the code analysis does not reference.
public enum MixinMemberKindName
{
    Field,
    Property,
    Function,
    Indexer,
    Implementation,
    Other
}