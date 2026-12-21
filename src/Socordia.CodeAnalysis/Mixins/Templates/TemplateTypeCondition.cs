namespace Socordia.CodeAnalysis.Mixins.Templates;

// `$if $type.StartsWith("System.ValueTuple") { … }`: the body stands only when the name of the type the mixin is applied to
// starts with `Prefix`. `$type` is that name; the check is a general text test, so a mixin can tell any types apart.
public sealed record TemplateTypeCondition(string Prefix, IReadOnlyList<TemplateFragment> Body) : TemplateFragment;
