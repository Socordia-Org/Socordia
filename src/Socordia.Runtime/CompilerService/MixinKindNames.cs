namespace Socordia.Core.CompilerService;

// Reads and writes the kinds of a mixin as the keywords its `for` clause uses, so a compiler error and an editor both
// name a kind the way the source does.
public static class MixinKindNames
{
    public static MixinKinds Parse(string kind) => kind switch
    {
        "class" => MixinKinds.Class,
        "struct" => MixinKinds.Struct,
        "union" => MixinKinds.Union,
        "enum" => MixinKinds.Enum,
        "interface" => MixinKinds.Interface,
        _ => MixinKinds.None
    };

    public static IEnumerable<string> Of(MixinKinds kinds)
    {
        if (kinds.HasFlag(MixinKinds.Class))
            yield return "class";

        if (kinds.HasFlag(MixinKinds.Struct))
            yield return "struct";

        if (kinds.HasFlag(MixinKinds.Union))
            yield return "union";

        if (kinds.HasFlag(MixinKinds.Enum))
            yield return "enum";

        if (kinds.HasFlag(MixinKinds.Interface))
            yield return "interface";
    }
}
