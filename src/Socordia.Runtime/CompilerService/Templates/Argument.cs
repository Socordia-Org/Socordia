namespace Socordia.Core.CompilerService.Templates;

// `$name` - the text of the argument for a parameter of the mixin.
public sealed class Argument(string parameter) : Fragment
{
    public string Parameter { get; } = parameter;
}