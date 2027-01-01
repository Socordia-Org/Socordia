namespace Socordia.CodeAnalysis.Mixins.Templates;

// `$fields { … }` or `$properties { … }`: the body stands once per member of `Kind`, with `Separator` between the
// repetitions. `Of`, when set, names another type whose members the loop repeats over instead of the included type.
public sealed record TemplateMemberLoop(MixinMemberKindName Kind, string Separator,
    IReadOnlyList<TemplateFragment> Body, string? Of = null) : TemplateFragment;
