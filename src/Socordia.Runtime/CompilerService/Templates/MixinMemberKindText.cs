namespace Socordia.Core.CompilerService.Templates;

// The source words of the member kinds, used to write a template back as source.
public static class MixinMemberKindText
{
    public static string Singular(MixinMemberKind kind) => kind switch
    {
        MixinMemberKind.Field => "field",
        MixinMemberKind.Property => "property",
        _ => kind.ToString().ToLowerInvariant()
    };

    public static string Plural(MixinMemberKind kind) => kind switch
    {
        MixinMemberKind.Field => "fields",
        MixinMemberKind.Property => "properties",
        _ => Singular(kind) + "s"
    };
}
