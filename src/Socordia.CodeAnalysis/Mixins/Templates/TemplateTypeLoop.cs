namespace Socordia.CodeAnalysis.Mixins.Templates;

// `$types(<separator>) { … }`: the body stands once per type argument of the variadic type parameter `Name`, in the
// written order, with `Separator` between the repetitions.
public sealed record TemplateTypeLoop(string Name, string Separator, IReadOnlyList<TemplateFragment> Body)
    : TemplateFragment;
