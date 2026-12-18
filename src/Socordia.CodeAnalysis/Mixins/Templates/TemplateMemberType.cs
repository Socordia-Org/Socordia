namespace Socordia.CodeAnalysis.Mixins.Templates;

// `$fieldType` or `$propertyType`: the declared type of the member of `Kind` of the current repetition.
public sealed record TemplateMemberType(MixinMemberKindName Kind) : TemplateFragment;
