namespace Socordia.CodeAnalysis.Mixins.Templates;

// `$field` or `$property`: the name of the member of `Kind` of the current repetition.
public sealed record TemplateMemberName(MixinMemberKindName Kind) : TemplateFragment;
