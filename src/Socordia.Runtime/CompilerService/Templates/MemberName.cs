namespace Socordia.Core.CompilerService.Templates;

// `$field` or `$property` - the name of the member of `Kind` of the current repetition.
public sealed class MemberName(MixinMemberKind kind) : Fragment
{
    public MixinMemberKind Kind { get; } = kind;
}
