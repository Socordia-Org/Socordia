namespace Socordia.CodeAnalysis.Mixins.Templates;

// `$fields { … }` or `$properties { … }`: the body stands once per member of `Kind`, with `Separator` between the
// repetitions.
public sealed record TemplateMemberLoop(MixinMemberKindName Kind, string Separator,
    IReadOnlyList<TemplateFragment> Body) : TemplateFragment;
