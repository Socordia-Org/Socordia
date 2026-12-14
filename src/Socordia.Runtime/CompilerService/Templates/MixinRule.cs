namespace Socordia.Core.CompilerService.Templates;

// The code of one `$code` side for the declared types it applies to: `*` fits every type, `*[]` every array.
public sealed class MixinRule(string side, string[] types, Fragment[] code)
{
    public string Side { get; } = side;
    public string[] Types { get; } = types;

    // The code, with `$value` standing for the expression the placeholder was written with.
    public Fragment[] Code { get; } = code;
}