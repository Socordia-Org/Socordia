namespace Socordia.CodeAnalysis.Mixins.Templates;

// A rule a mixin declares for one side and a set of declared types.
public sealed record MixinRuleTemplate(string Side, IReadOnlyList<string> Types, IReadOnlyList<TemplateFragment> Code);