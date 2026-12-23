namespace Socordia.CodeAnalysis.Mixins.Templates;

// `$splice(name)`: inserts the fragments of the quoted binding `name` at this position.
public sealed record TemplateSplice(string Name) : TemplateFragment;
