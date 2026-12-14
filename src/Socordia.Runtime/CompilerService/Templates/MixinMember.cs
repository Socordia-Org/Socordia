namespace Socordia.Core.CompilerService.Templates;

// A member the mixin generates for every type that includes it.
public sealed class MixinMember(MixinMemberKind kind, Fragment[] body)
{
    public MixinMemberKind Kind { get; } = kind;

    public Fragment[] Body { get; } = body;
}