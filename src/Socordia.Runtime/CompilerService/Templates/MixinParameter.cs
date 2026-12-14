namespace Socordia.Core.CompilerService.Templates;

// A parameter of the mixin, whose argument a `$name` placeholder stands in for.
public sealed class MixinParameter(string name, string type, Fragment[] defaultValue)
{
    public string Name { get; } = name;

    // The declared type as it is written.
    public string Type { get; } = type;

    // The default, or an empty list when the parameter has none.
    public Fragment[] DefaultValue { get; } = defaultValue;
}