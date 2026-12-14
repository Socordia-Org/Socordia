namespace Socordia.CodeAnalysis.Mixins.Templates;

// A member the mixin generates, as the kind a tool shows and the fragments it is written as.
public sealed record MixinMemberTemplate(string Kind, IReadOnlyList<TemplateFragment> Body);