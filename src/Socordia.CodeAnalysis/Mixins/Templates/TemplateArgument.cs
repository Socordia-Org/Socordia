namespace Socordia.CodeAnalysis.Mixins.Templates;

// A placeholder of a parameter or loop variable, such as `$name`. Transforms written after it, such as `|pascal`, are
// kept as written in `Transforms`, so the template renders the same text it was written with.
public sealed record TemplateArgument(string Parameter, string Transforms = "") : TemplateFragment;