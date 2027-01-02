namespace Socordia.CodeAnalysis.Mixins;

// The source of a mixin rendered for one target, so an editor can show the code the expansion generated.
public sealed record GeneratedMixinSource(string Target, string Mixin, string Source,
    IReadOnlyList<ExpansionRuleTrace>? Rules = null, IReadOnlyList<ExpansionEvent>? Events = null);
