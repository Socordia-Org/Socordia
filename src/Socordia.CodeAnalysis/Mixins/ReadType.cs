namespace Socordia.CodeAnalysis.Mixins;

// The members of a type a mixin reads without being applied to it. Inherited ones come first.
internal sealed record ReadType(IReadOnlyList<MixinField> Fields, IReadOnlyList<MixinField> Properties,
    IReadOnlyList<MixinLogicMember> Members, IReadOnlyList<MixinLogicMember> Parameters, bool HasIndexer = false);
