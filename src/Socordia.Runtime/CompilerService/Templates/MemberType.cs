namespace Socordia.Core.CompilerService.Templates;

// `$fieldType` or `$propertyType` - the declared type of the member of `Kind` of the current repetition.
public sealed class MemberType(MixinMemberKind kind) : Fragment
{
    public MixinMemberKind Kind { get; } = kind;
}
