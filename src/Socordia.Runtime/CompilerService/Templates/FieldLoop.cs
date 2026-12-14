namespace Socordia.Core.CompilerService.Templates;

// `$fields { … }` - the body stands once per field of the type, `Separator` stands between the repetitions.
public sealed class FieldLoop(string separator, Fragment[] body) : Fragment
{
    public string Separator { get; } = separator;
    public Fragment[] Body { get; } = body;
}