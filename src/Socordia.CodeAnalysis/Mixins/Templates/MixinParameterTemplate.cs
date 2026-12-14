namespace Socordia.CodeAnalysis.Mixins.Templates;

// A parameter of the mixin, whose argument a `$name` placeholder stands in for.
public sealed record MixinParameterTemplate(string Name, string Type, IReadOnlyList<TemplateFragment> Default);