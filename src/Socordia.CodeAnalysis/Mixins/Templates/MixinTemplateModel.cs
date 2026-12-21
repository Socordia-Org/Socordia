namespace Socordia.CodeAnalysis.Mixins.Templates;

// What a mixin declaration generates, as far as the expansion needs it. A compilation reads it from the type a mixin
// of a referenced library compiles to: the declaration itself left the tree, and its members are expanded into every
// type that includes the mixin.
public sealed record MixinTemplateModel(
    string Name,
    IReadOnlyList<string> TypeParameters,
    IReadOnlyList<string> TargetKinds,
    IReadOnlyList<MixinParameterTemplate> Parameters,
    IReadOnlyList<string> Requirements,
    IReadOnlyList<string> Implementations,
    IReadOnlyList<string> Annotations,
    IReadOnlyList<MixinMemberTemplate> Members,
    IReadOnlyList<MixinRuleTemplate> Rules,
    // The default of each type parameter, aligned with TypeParameters; null where none is written.
    IReadOnlyList<string?>? TypeParameterDefaults = null,
    // The `where` clauses of the type parameters, as `T : class, IMarker` each.
    IReadOnlyList<string>? GenericConstraints = null,
    // The declaration as it was written, including its annotations, when the library kept it.
    string? Source = null);