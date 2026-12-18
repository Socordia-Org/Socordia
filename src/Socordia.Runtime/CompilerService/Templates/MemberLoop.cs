namespace Socordia.Core.CompilerService.Templates;

// `$fields { … }` or `$properties { … }` - the body stands once per member of `Kind` of the type, `Separator` stands
// between the repetitions.
public sealed class MemberLoop(MixinMemberKind kind, string separator, Fragment[] body) : Fragment
{
    public MixinMemberKind Kind { get; } = kind;
    public string Separator { get; } = separator;
    public Fragment[] Body { get; } = body;
}
