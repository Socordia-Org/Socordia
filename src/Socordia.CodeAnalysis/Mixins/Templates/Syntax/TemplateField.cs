namespace Socordia.CodeAnalysis.Mixins.Templates.Syntax;

// A field of the type that includes a mixin, as a `$fields` loop sees it.
public sealed record TemplateField(string Name, string TypeName);
