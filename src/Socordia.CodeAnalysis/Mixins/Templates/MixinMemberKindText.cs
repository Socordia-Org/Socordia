namespace Socordia.CodeAnalysis.Mixins.Templates;

// The words of the member kinds in the source: `$field`/`$fields` and `$property`/`$properties`.
public static class MixinMemberKindText
{
    public static string Singular(MixinMemberKindName kind) => kind switch
    {
        MixinMemberKindName.Field => "field",
        MixinMemberKindName.Property => "property",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind has no loop placeholder.")
    };

    public static string Plural(MixinMemberKindName kind) => kind switch
    {
        MixinMemberKindName.Field => "fields",
        MixinMemberKindName.Property => "properties",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind has no loop placeholder.")
    };

    public static bool TryParseLoop(string text, out MixinMemberKindName kind)
    {
        switch (text)
        {
            case "fields":
                kind = MixinMemberKindName.Field;
                return true;
            case "properties":
                kind = MixinMemberKindName.Property;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}
