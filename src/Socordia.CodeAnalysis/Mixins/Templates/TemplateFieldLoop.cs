namespace Socordia.CodeAnalysis.Mixins.Templates;

public sealed record TemplateFieldLoop(string Separator, IReadOnlyList<TemplateFragment> Body) : TemplateFragment;