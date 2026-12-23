namespace Socordia.Core.CompilerService.Templates;

// `$splice(name)` - the fragments of the quoted binding `name`, inserted at this position.
public sealed class Splice(string name) : Fragment
{
    public string Name { get; } = name;
}
