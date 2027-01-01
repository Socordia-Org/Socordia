namespace Socordia.Core.CompilerService.Templates;

// `$fields { … }` or `$properties { … }` - the body stands once per member of `Kind` of the type, `Separator` stands
// between the repetitions. `Of`, when set, names another type whose members the loop repeats over.
public sealed class MemberLoop(MixinMemberKind kind, string separator, Fragment[] body) : Fragment
{
    public MixinMemberKind Kind { get; } = kind;
    public string Separator { get; } = separator;
    public Fragment[] Body { get; } = body;

    // The type named by `of:`, or null for the type the mixin is included in. A loop of an older library has none.
    public string? Of { get; init; }
}
